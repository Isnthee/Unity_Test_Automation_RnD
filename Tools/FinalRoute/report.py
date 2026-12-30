"""Create a standalone local report for a verified real-time PlayMode series."""
import argparse
import hashlib
import json
import re
from pathlib import Path
import statistics
import math
import xml.etree.ElementTree as ET


def read(source):
    return json.loads(source.read_text(encoding='utf-8-sig'))


def digest(source):
    return hashlib.sha256(source.read_bytes()).hexdigest()


def check(ok, message):
    if not ok:
        raise ValueError(message)


def wilson95(k, n):
    z = statistics.NormalDist().inv_cdf(0.975)
    p = k/n
    denom = 1 + z*z/n
    center = (p + z*z/(2*n))/denom
    half = z*math.sqrt(p*(1-p)/n + z*z/(4*n*n))/denom
    return [max(0.0, center - half), min(1.0, center + half)]


def public_xml(path):
    raw = path.read_text(encoding='utf-8-sig')
    # Keep the complete NUnit result and test output. The assembly path is local to the runner.
    xml = re.sub(r'fullname="[A-Za-z]:[/\\][^"]*[/\\]EllenQA\.PlayMode\.dll"',
                 'fullname="EllenQA.PlayMode.dll"', raw)
    xml = re.sub(r'[A-Za-z]:[/\\][^<>\n]*?[/\\]Assets[/\\]', 'Assets/', xml)
    check(ET.fromstring(xml).find('.//test-case').get('fullname') ==
          'EllenQA.FinalJourneyTests.OriginalRoute_9034', path)
    return xml


def publish(folder, audit_dir, dest):
    check(not dest.exists(), 'Choose a new evidence directory')
    audit = read(audit_dir/'summary.json')
    plan, series = read(folder/'plan.json'), read(folder/'summary.json')
    outcomes = series['results']
    n = len(outcomes)
    check([g['seed'] for g in outcomes] == plan['seed_list'] and
          n == len(set(plan['seed_list'])) == audit['attempted'] and
          len(audit['runs']) == n and audit['errors'] == 0, 'Incomplete evidence')
    check(plan['model_sha256'] == digest(Path(__file__).resolve().parents[2] /
          'ReinforcementLearning/Final/best-9034.pt'), 'Model mismatch')
    wins = [g for g in outcomes if g['passed']]
    count = len(wins)
    check(count == audit['passed'] == series['passed'] and n-count == audit['failed'], 'Disagreement')
    times = []
    records, rows, misses = {}, [], []
    bgm = returns = resumed = deaths = body = calls = mismatches = 0
    lo, hi = wilson95(count, n)
    published = dict(series, results=[], wilson_95=[lo, hi], rate=count/n)
    stage_names = read(Path(__file__).resolve().parents[2]/'Config/RouteSpec.json')['stages']
    for order, (g, row) in enumerate(zip(outcomes, audit['runs']), 1):
        seed = str(g['seed'])
        src = folder/seed
        check(row['seed'] == g['seed'] and row['verdict'] == ('PASS' if g['passed'] else 'FAIL')
              and digest(src/'Results.xml') == row['xmlSha256'].lower(), seed)
        log = (src/'player.log').read_text(encoding='utf-8', errors='replace')
        route = re.findall(r'^FINAL_ROUTE (.+)$', log, re.M)
        check(len(route) == 1, 'Incomplete route log ' + seed)
        detail = dict(p.split('=', 1) for p in route[0].split())
        # Older timeout runs closed the player before the terminal observation.
        # Only the recorded end-of-route clock is a valid fallback for those runs.
        case, = ET.parse(src/'Results.xml').findall('.//test-case')
        test_seconds = float(case.attrib['duration'])
        play_seconds = float(g['elapsed'] if 'elapsed' in g else detail['elapsed'])
        check(all(math.isfinite(t) and t > 0 for t in (test_seconds, play_seconds)),
              f'Invalid timing for {seed}')
        if g['passed']:
            times.append(play_seconds)
        published['results'].append(dict(g, verified_route=detail, collector=row['verdict'],
                                         testSeconds=test_seconds, playSeconds=play_seconds))
        check(row['stages'] == int(detail['stages']) and
              int(detail['actions']) == (src/'keys.bin').stat().st_size, seed)
        lines = [line for line in log.splitlines() if line.startswith(
                 ('ELLEN_QA ', 'FINAL_ROUTE ', 'FINAL_MUSIC ', 'ZERO scene=', 'ZERO gate=',
                  'ZERO platform moved ', 'ZERO result='))]
        music = [x for x in lines if x.startswith('FINAL_MUSIC ')]
        check(len(music) == len(g['music']) == len([x for x in lines if x.startswith('ZERO scene=')]) and
              all('playing=True' in x and 'mute=False' in x and 'paused=False' in x and
                  float(x.split('sourcePeak=')[1].split()[0]) > 0 and
                  float(x.split('listenerPeak=')[1].split()[0]) > 0 for x in music), seed)
        bgm += len(music)
        returns += int(detail['forced'])
        deaths += int(detail['deaths'])
        resumed += int(detail['resumed'])
        calls += int(detail['actions'])
        mismatches += int(detail['mismatches'])
        body += int(int(detail['forced']) + int(detail['deaths']) > 0)
        records[seed+'/Results.xml'] = public_xml(src/'Results.xml')
        records[seed+'/evidence.txt'] = '\n'.join(lines) + '\n'
        if not g['passed']:
            cleared = int(detail['stages'])
            pending = stage_names[cleared]['stage'] if cleared < 16 else '보스방 입구 확인'
            last = re.findall(r'^ZERO gate=\d+ .*?pos=(\([^)]+\))', log, re.M)
            where = ' 마지막 통과 좌표 ' + last[-1] + '.' if last else ''
            if 'last_observation' in g:
                obs = g['last_observation']
                where += f" 마지막 관측 좌표 ({obs['x']:.2f}, {obs['y']:.2f}), {obs['elapsed']:.2f}초."
            misses.append(f"- 시드 {seed} · {detail['stages']}구간 통과 후 "
                          f"Zone {detail['scenes'].split(',')[-1]}에서 종료. "
                          f"다음 검증 대상 {pending}.{where} "
                          f"종료 사유 {detail['result']} · [Unity XML]({seed}/Results.xml)")
        rows.append(f"| {order} | {seed} | {row['verdict']} | {detail['stages']}/16 | "
                    f"{play_seconds:.1f} | {test_seconds:.1f} | {detail['forced']} / {detail['deaths']} / {detail['resumed']} "
                    f"| {len(music)} | [XML]({seed}/Results.xml) · [로그]({seed}/evidence.txt) |")
    intro = [
        '# 메인 시나리오 반복 측정 · E2E-01', '',
        f"**{count}/{n}회 통과 · {100*count/n:.1f}%**  ·  Wilson 95% 신뢰구간 {100*lo:.1f}~{100*hi:.1f}%", '',
        'Zone 1 → Zone 2 → Zone 3 → Zone 2 → Zone 4 → Zone 2 보스방 입구  \n'
        '16구간과 씬 전환 순서, 무기 2개와 열쇠 3개 보유 여부, 보스방 문과 입장 안내, 조작 가능 상태 확인. '
        '보스방 입장은 범위에서 제외', '',
        f"- Unity Test Framework · Windows PlayMode · 1배속 · D3D11 · 최대 {plan['parallel']}판 동시 실행",
        f"- 매회 새 Unity 플레이어로 Zone 1에서 시작. 제한 시간 10분 초과 시 Fail",
        f"- 게임 내부의 지형과 경로 정보를 바탕으로 모델이 직접 키 선택. 모델 입력 {calls:,}회 중 가상 키보드와 불일치 {mismatches}회",
        f"- 강제 복귀 또는 사망 발생 {body}판. 강제 복귀 {returns}회, 사망 {deaths}회, 조작 재개 {resumed}회",
        f"- 씬 방문 {bgm}회에서 배경음악 재생과 Unity 오디오 출력 신호 확인. 동시 실행 시 플레이어별 음량 1/{plan['parallel']}로 설정",
    ]
    if times:
        intro.append(f'- 완주 시간 중앙값 {statistics.median(times):.1f}초, 최단 {min(times):.1f}초, 최장 {max(times):.1f}초')
    if misses:
        intro += ['', '## 미완주 기록', '', *misses, '',
                  '마지막 통과 좌표는 해당 구간 완료 시점의 캐릭터 위치. 게임 결함 여부는 추가 확인 필요']
    intro += ['', '## 회차별 결과', '',
              '| 회차 | 시드 | 결과 | 통과 구간 | 플레이(초) | Unity 검사(초) | 강제 복귀 / 사망 / 재개 | 음악 확인 횟수 | 근거 |',
              '|---:|---:|---|---:|---:|---:|---:|---:|---|', *rows, '',
              '[실행 조건](plan.json) · [전체 집계](summary.json)',
              '', '완주 시간은 통과한 회차의 플레이 시간 기준. Unity 검사 시간은 XML에 기록된 개별 테스트 실행 시간으로 초기화와 검증 포함. '
              '보고서의 XML에서 로컬 절대 경로 제거, 로그에서 해당 검증 항목만 발췌. '
              '완주율은 위 시드와 실행 조건에서 측정한 결과']
    records['README.md'] = '\n'.join(intro) + '\n'
    for name, data in [('plan.json', plan), ('summary.json', published)]:
        records[name] = json.dumps(data, indent=2, ensure_ascii=False) + '\n'
    for path, text in records.items():
        check(not re.search(r'[A-Za-z]:[/\\]|-zeroToken|\\\\Users\\', text, re.I), 'Local identifiers in ' + path)
    for path, text in records.items():
        output = dest/path
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(text, encoding='utf-8', newline='\n')
    print(count, n, len(records), 'files', dest)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('series', type=Path)
    parser.add_argument('audit', type=Path)
    parser.add_argument('output', type=Path)
    opt = parser.parse_args()
    publish(opt.series, opt.audit, opt.output)
