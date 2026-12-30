"""One frozen policy session for an existing Unity Editor PlayMode test on Windows."""
import _winapi
import argparse
import json
import secrets
import socket
import time
from pathlib import Path

import torch

from policy import frozen
from run import MODEL, exchange, model_args, read_evidence


def publish(path, text):
    temp = path.with_suffix(path.suffix + '.tmp')
    temp.write_bytes(text.encode('utf-8'))
    temp.replace(path)


def serve(folder, seed, parent, result):
    ready = folder / 'editor-args.txt'
    done = folder / 'editor-finished.flag'
    log = folder / 'Editor.log'
    xml = folder / 'Results.xml'
    masks = bytearray()

    def stopped():
        if _winapi.WaitForSingleObject(parent, 0) != _winapi.WAIT_TIMEOUT:
            raise RuntimeError('Unity Editor exited before completing the test')
        return done.is_file()

    torch.set_num_threads(1)
    torch.set_num_interop_threads(1)
    session = frozen.Session(frozen.load(MODEL), seed)
    if stopped() or ready.exists() or xml.exists():
        raise RuntimeError('Expected a new Editor test directory')
    with socket.socket() as server:
        token = secrets.token_hex(24)
        server.bind(('127.0.0.1', 0))
        server.listen(1)
        server.settimeout(1)
        publish(ready, '\n'.join(model_args(server, token, seed, 1)) + '\n')
        try:
            exchange(server, token, session, result, masks, stopped)
        except Exception as exc:
            result['error'] = str(exc)
        finally:
            ready.unlink(missing_ok=True)

    # UTF saves its XML after the final observation and the return to Edit Mode.
    deadline = time.monotonic() + 90
    while not stopped():
        if time.monotonic() >= deadline:
            raise TimeoutError('Editor did not finish writing the PlayMode result')
        time.sleep(.1)
    read_evidence(folder, log, xml, result, masks, editor=True)
    if result.get('xml_error') or not masks:
        raise ValueError('Missing UTF result or model decisions')
    if result.get('error') and not (result['error'] == 'Closed by test player'
                                    and result['utf'] == 'Failed'):
        raise RuntimeError(result['error'])
    if not result['passed'] and result['utf'] != 'Failed':
        raise ValueError('PlayMode result and frozen model evidence disagree')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--parent', type=int, required=True)
    parser.add_argument('--seed', type=int, required=True)
    args = parser.parse_args()
    if not 0 < args.seed < 2147483647 or args.parent <= 0:
        parser.error('Invalid seed or parent process')
    folder = args.output.resolve(strict=True)
    result = dict(seed=args.seed, model_sha256=frozen.SHA256, actions=0,
                  passed=False, host='UnityEditor', exit=2)
    try:
        parent = _winapi.OpenProcess(_winapi.SYNCHRONIZE, False, args.parent)
        try:
            serve(folder, args.seed, parent, result)
        finally:
            _winapi.CloseHandle(parent)
    except Exception as exc:
        result.update(exit=2, passed=False, error=str(exc))
    publish(folder / 'final.json', json.dumps(result, indent=2))
    return result['exit']


if __name__ == '__main__':
    raise SystemExit(main())
