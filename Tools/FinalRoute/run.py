"""Run a built Unity Test Framework PlayMode player. One new process per seed."""
import argparse
import hashlib
import json
import os
import re
import secrets
import socket
import struct
import threading
import time
import xml.etree.ElementTree as ET
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from contextlib import nullcontext
import numpy as np
import torch
from policy import frozen
from desktop import Player, private_desktop

ROOT = Path(__file__).resolve().parents[2]
MODEL = ROOT / 'ReinforcementLearning/Final/best-9034.pt'
LOCK = threading.Lock()


def digest(f):
    return hashlib.sha256(f.read_bytes()).hexdigest()


def recv(sock, size):
    packet = bytearray()
    while len(packet) < size:
        chunk = sock.recv(size - len(packet))
        if not chunk:
            raise EOFError('Closed by test player')
        packet.extend(chunk)
    return packet


def model_args(server, token, seed, voices):
    return ['-zeroModel', str(MODEL), '-zeroIdentity', frozen.SHA256,
            '-zeroToken', token, '-zeroPort', str(server.getsockname()[1]),
            '-zeroSeed', str(seed), '-qaVoices', str(voices)]


def exchange(server, token, session, result, masks, stopped):
    """The editor and standalone player must use the same observations and policy."""
    last_sample = None
    try:
        until = time.monotonic() + 90
        while True:
            try:
                conn, _ = server.accept()
                break
            except socket.timeout:
                if stopped() or time.monotonic() >= until:
                    raise TimeoutError('Unity did not start the PlayMode test')
        with conn:
            conn.settimeout(30)
            conn.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            if recv(conn, 48) != token.encode('ascii'):
                raise ValueError('Unexpected client')
            last = 0
            while True:
                s = np.frombuffer(recv(conn, frozen.LEN*4), dtype='<f4')
                if not np.isfinite(s).all() or s[0] != len(masks) or s[11] != last or s[24] != last or s[12]:
                    raise ValueError('Observation or input mismatch')
                last_sample = s
                if not masks:
                    if (s[2],s[5],s[6],s[7],s[8]) != (1,5,0,0,0):
                        raise ValueError('Expected original Zone1 start')
                    result['aspect'] = round(float(s[19]),5)
                if s[9]:
                    result.update(end=int(s[9]), stage=int(s[7]), zone=int(s[2]), items=int(s[6]),
                                  hp=int(s[5]), ticks=int(s[1]), elapsed=round(float(s[23]),3),
                                  maxGap=int(s[31]), deaths=int(s[15]), forced=int(s[14]), resumed=int(s[16]))
                    break
                with LOCK:
                    last = session.act(s)
                conn.sendall(struct.pack('<i',last))
                masks.append(last)
    finally:
        result['actions'] = len(masks)
        if last_sample is not None:
            result['last_observation'] = dict(zone=int(last_sample[2]), x=float(last_sample[3]),
                                              y=float(last_sample[4]), hp=int(last_sample[5]),
                                              stage=int(last_sample[7]), point=int(last_sample[8]),
                                              elapsed=float(last_sample[23]))


def read_evidence(folder, log, xml, result, masks, *, editor=False):
    (folder/'keys.bin').write_bytes(masks)
    text = log.read_text(encoding='utf-8',errors='replace') if log.is_file() else ''
    evidence = [line for line in text.splitlines() if line.startswith(('FINAL_ROUTE ','FINAL_MUSIC ','ELLEN_QA ','ZERO scene=', 'ZERO gate=', 'ZERO result='))]
    (folder/'evidence.txt').write_text('\n'.join(evidence)+'\n', encoding='utf-8')
    result['music'] = re.findall(r'^FINAL_MUSIC visit=\d+ zone=(Zone\d+)',text,re.M)
    for key in ('arrivals','graces','mismatches'):
        matched = re.search(r'^FINAL_ROUTE .*?\b'+key+r'=(\d+)',text,re.M)
        if matched:
            result[key] = int(matched[1])
    # The fixture clock can expire a frame before the final observation is sent.
    # Keep any other broken connection as a runner error, never infer a pass.
    route_lines = re.findall(r'^FINAL_ROUTE (.+)$', text, re.M)
    if len(route_lines) == 1:
        route = dict(pair.split('=', 1) for pair in route_lines[0].split() if '=' in pair)
        result['route_result'] = route.get('result')
        if (result.get('error') == 'Closed by test player' and route.get('result') == 'timeout'
                and route.get('actions') == str(len(masks)) and float(route.get('elapsed', 0)) >= 600):
            result['terminal_packet'] = False
            result.update(stage=int(route['stages']), zone=int(route['scenes'].split(',')[-1]),
                          elapsed=float(route['elapsed']), deaths=int(route['deaths']),
                          forced=int(route['forced']), resumed=int(route['resumed']))
    try:
        tests = ET.parse(xml).findall('.//test-case')
        if len(tests) != 1 or not tests[0].get('fullname','').endswith('FinalJourneyTests.OriginalRoute_9034'):
            raise ValueError('Unexpected NUnit test count or name')
        result['utf'] = tests[0].get('result')
        if editor:
            # The Editor stays open. Report the UTF result as the server's exit code.
            result['exit'] = {'Passed': 0, 'Failed': 1}.get(result['utf'], 2)
        if result['utf'] != 'Passed':
            result['failure'] = tests[0].findtext('failure/message','No diagnostic')[:700]
            if result.get('terminal_packet') is False and 'timeout' in result['failure'] and result.get('exit') == 1:
                result['transport_note'] = result.pop('error')
        result['passed'] = (result.get('exit') == 0 and result['utf']=='Passed' and not result.get('error')
                            and result.get('end') == 1 and result.get('stage') == 16 and result.get('items') == 31
                            and result.get('mismatches') == 0 and result['music']==['Zone1','Zone2','Zone3','Zone2','Zone4','Zone2'])
    except Exception as e:
        result['xml_error'] = str(e)


def launch(seed, net, args, desk, folder):
    player = None
    result = dict(seed=seed, passed=False, model_sha256=frozen.SHA256, actions=0)
    masks = bytearray()
    log, xml = folder/'player.log', folder/'Results.xml'
    session = frozen.Session(net, seed)
    try:
        with socket.socket() as server:
            token = secrets.token_hex(24)
            server.bind(('127.0.0.1', 0))
            server.listen(1)
            server.settimeout(1)
            command = ['-force-d3d11', '-screen-width', '800' if args.show else '320',
                       '-screen-height', '600' if args.show else '240', '-screen-fullscreen', '0',
                       '-job-worker-count', '2', '-logFile', str(log), '-zeroXml', str(xml)]
            command.extend(model_args(server, token, seed, args.parallel))
            if not args.show:
                command.insert(0, '-batchmode')
            player = Player(args.player, command, desk)
            exchange(server, token, session, result, masks, lambda: player.status() is not None)
    except Exception as exc:
        result['error'] = str(exc)
    finally:
        if player:
            result['exit'] = player.status(15000)
            player.dispose()
    read_evidence(folder, log, xml, result, masks)
    (folder/'run.json').write_text(json.dumps(result, indent=2), encoding='utf-8')
    print(json.dumps(result),flush=True)
    return result


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--player', type=Path, required=True)
    p.add_argument('--output', type=Path, required=True)
    p.add_argument('--seed', type=int, required=True)
    p.add_argument('--rounds', type=int, default=1)
    p.add_argument('--parallel', type=int, default=1)
    p.add_argument('--show', action='store_true')
    a = p.parse_args()
    if not 1 <= a.parallel <= min(20,a.rounds) or a.show and a.parallel != 1:
        p.error('Use at most 20 workers, one for visible games')
    if not 0 < a.seed <= 2147483647-a.rounds:
        p.error('Invalid seed range')
    a.player = a.player.resolve(strict=True)
    if digest(a.player.parent/'Config/EllenQA/RouteSpec.json') != digest(ROOT/'Config/RouteSpec.json'):
        raise ValueError('RouteSpec must match repository')
    a.output = a.output.resolve()
    a.output.mkdir(parents=True,exist_ok=False)
    seeds = list(range(a.seed,a.seed+a.rounds))
    for seed in seeds:
        (a.output/str(seed)).mkdir()
    meta = dict(model_sha256=frozen.SHA256, player_sha256=digest(a.player),
                assembly_sha256=digest(a.player.parent/'FinalQA_Data/Managed/Assembly-CSharp.dll'),
                seed_list=seeds, parallel=a.parallel, version=9034, sharp=frozen.SHARP, speed=1,
                audio=True, show=a.show, batch=not a.show, torch=torch.__version__)
    (a.output/'plan.json').write_text(json.dumps(meta,indent=2),encoding='utf8')
    torch.set_num_threads(1)
    torch.set_num_interop_threads(1)
    with (nullcontext(None) if a.show else private_desktop()) as desk:
        net = frozen.load(MODEL)
        print(f'9034 UTF 1x, {a.rounds} run(s), {a.parallel} players, BGM on, seed {a.seed}',flush=True)
        with ThreadPoolExecutor(a.parallel) as pool:
            futures = []
            for seed in seeds:
                futures.append(pool.submit(launch,seed,net,a,desk,a.output/str(seed)))
                if len(futures) < a.parallel:
                    time.sleep(.7)
            runs = [f.result() for f in futures]
    passed = sum(r['passed'] for r in runs)
    summary = dict(meta, attempted=len(seeds), passed=passed, failed=len(seeds)-passed, results=runs)
    (a.output/'summary.json').write_text(json.dumps(summary,indent=2),encoding='utf-8')
    print('UTF Passed',passed,'/',len(seeds),flush=True)
    return 0 if passed == len(seeds) else 1


if __name__=='__main__':
    raise SystemExit(main())
