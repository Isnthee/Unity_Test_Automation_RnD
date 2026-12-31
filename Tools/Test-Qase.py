"""Offline integration test for the Windows Qase sender.

Run with Python 3 on Windows. By default, generate a temporary 57-case sample.
Pass --summary path/to/summary.json for a completed All, Journey, Conditions or three-round Box run.
Only a loopback listener and a dummy token are used. No Unity or Qase account.
"""
import argparse
import base64
from collections import Counter
from decimal import Decimal, ROUND_HALF_UP
from email import policy
from email.parser import BytesParser
from hashlib import sha256
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import threading
from urllib.parse import parse_qs, urlsplit
import xml.etree.ElementTree as ET


REPO = Path(__file__).resolve().parents[1]
POWERSHELL = Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
TOKEN = "fake-qase-test"
LINKED = {"PM-01", "PM-02", "PM-06", "AI-01", "AI-02", "AI-03", "AI-06", "AI-07"}
CONDITIONS = {"PM-03": {"KeyFirst", "KeyReturn"}, "AI-04": {"Zone2b"},
              "AI-05": {"Zone4b"}, "AI-08": {"Retry"}}
SCRIPT = r"""
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
try {
    . './Tools/QaseApi.ps1'
    # Advance the simulated queue clock without making the developer wait several minutes.
    if ($env:QA_TEST_QUEUE -eq '1') {
        $script:waited = 0
        function Start-Sleep([int]$Seconds) { $script:waited += $Seconds }
    }
    $plan = Get-QasePlan -SummaryPath $env:QA_TEST_SUMMARY
    $client = New-QaseClient -Token 'fake-qase-test' -BaseUrl $env:QA_TEST_URL
    try {
        $r = Send-QasePlan -Plan $plan -Project 'UGQA' -Client $client -StateDir $env:QA_TEST_STATE
        if ($env:QA_TEST_QUEUE -eq '1' -and $script:waited -lt 60) { throw 'POLL_WINDOW_TOO_SHORT' }
        $r | ConvertTo-Json -Depth 6 -Compress
    } finally { $client.Dispose() }
} catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 1
}
"""


def check(ok, message):
    if not ok:
        raise AssertionError(message)


def check_public(text):
    check(TOKEN not in text and "qa-test-sensitive" not in text
          and not re.search(r"[a-zA-Z]:[\\/]|/Users/|/home/", text, re.I),
          "Local path or token leaked in request")


def expected_from_xml(summary):
    """Independently derive the TC IDs, outcomes and summed individual clocks."""
    batch = json.loads(summary.read_text(encoding="utf-8-sig"))
    suite = batch["suite"]
    check(suite in ("All", "Journey", "Conditions", "Box") and batch["verdict"] in ("PASS", "FAIL", "INCOMPLETE")
          and (suite in ("Box", "Conditions") or batch.get("journeyModel") == "best-9034.pt"),
          "Use a completed three-round Box, Conditions, final-model All or Journey")
    catalog = json.loads((REPO / "Config/CaseCatalog.json").read_text(encoding="utf-8-sig"))
    by_fixture = {v: k for k, v in catalog.items() if not k.startswith("DG-")}
    ids = {"All": set(by_fixture.values()), "Journey": {"E2E-01"}, "Conditions": set(CONDITIONS),
           "Box": {"TC-BOX-001"}}[suite]
    checks = set(batch.get("journeyChecks", []))
    independent = set(batch.get("independentCases", []))
    if checks:
        check(suite in ("All", "Journey") and checks in (LINKED, LINKED.union(CONDITIONS)),
              "Unexpected shared checks")
        ids.update(checks)
    split = checks == LINKED or suite == "Conditions"
    check(independent == (set(CONDITIONS) if split and suite != "Journey" else set()),
          "Unexpected independent tests")
    independent_jobs = {tc: set() for tc in independent}
    evidence = {}
    attempts = Counter()
    status, seconds = {}, Counter()
    def files(tc, job):
        folder = summary.parent / "Failures" / tc / job
        for filename in ("failure.png", "before.png", "error.log"):
            source = folder / filename
            if source.is_file():
                label = f"{tc}_{job}_{source.stem}" + (".png" if source.suffix == ".png" else ".txt")
                digest = sha256(source.read_bytes()).digest() if source.suffix == ".png" else None
                evidence[label] = (tc, job, digest)

    for run in batch["runs"]:
        check(re.fullmatch(r"[\w-]+/run\.json", run["report"]), "Unexpected report path")
        xml = (summary.parent / run["report"]).with_name("Results.xml")
        for node in ET.parse(xml).iter("test-case"):
            tc = by_fixture[node.attrib["fullname"]]
            if tc in independent:
                independent_jobs[tc].add(xml.parent.name)
            attempts[tc] += 1
            seconds[tc] += Decimal(node.attrib["duration"])
            outcome = {"Passed": "passed", "Failed": "failed"}[node.attrib["result"]]
            if outcome == "failed":
                files(tc, xml.parent.name)
            if status.get(tc) != "failed":
                status[tc] = outcome
        if xml.parent.name == "Journey" and checks:
            for line in xml.with_name("Editor.log").read_text(encoding="utf-8-sig").splitlines():
                if not line.startswith("FINAL_CHECK "):
                    continue
                data = json.loads(line[len("FINAL_CHECK "):])
                tc = data["caseId"]
                check(tc in checks, "Unknown check in journey")
                attempts[tc] += 1
                seen = set(data["facts"])
                missing = set(data["required"]) - seen
                triggered = any(a in seen and b in missing for a, b in
                                [("pressed","liftMoved"), ("onPad","pressed"), ("switchEvent","opened")])
                if data["error"]:
                    outcome = "failed" if data["error"].startswith("INVENTORY_LOST ") else "blocked"
                elif not triggered and (missing.intersection(data["optional"]) or (tc=="PM-03" and not data["keyPath"])):
                    outcome = "skipped"
                elif missing:
                    outcome = "failed"
                else:
                    outcome = "skipped" if tc=="PM-03" else "passed"
                status[tc] = outcome
                if outcome == "failed":
                    files(tc, "Journey")
    check(dict(attempts) == {tc: {"TC-BOX-001": 3, "PM-03": 1 if "PM-03" in checks else 2}.get(tc, 1) for tc in ids},
          "Unexpected TC IDs or number of attempts in XML")
    if independent:
        check(independent_jobs == CONDITIONS, "Independent jobs did not cover both paths and three fixtures")
    if split:
        states = {"Pass": "passed", "Fail": "failed", "Blocked": "blocked", "Incomplete": "skipped"}
        check({tc: states[s] for tc, s in batch["caseStatuses"].items()} == status,
              "Unexpected per-case totals in summary")
    times = {tc: int((Decimal(seconds[tc]) * 1000).to_integral_value(rounding=ROUND_HALF_UP)) for tc in ids}
    return batch["batchId"], status, times, evidence


def page(items, query):
    offset = int(query.get("offset", ["0"])[0])
    limit = int(query.get("limit", ["10"])[0])
    check(0 <= offset and 1 <= limit <= 100, "Invalid page offset or limit")
    rows = items[offset:offset + limit]
    return dict(total=len(items), filtered=len(items), count=len(rows), entities=rows)


class FakeQase:
    """A dedicated empty project; the same store survives separate sender invocations."""
    def __init__(self, batch, outcomes, times, evidence, shared, keyboard=False):
        self.shared = shared
        self.keyboard = keyboard
        self.batch, self.expected, self.times = batch, outcomes, times
        self.evidence, self.uploaded = evidence, {}
        self.suites, self.cases, self.runs, self.results = [], [], [], []
        self.unrelated = []
        self.posts, self.reads, self.errors = [], [], []
        self.fault = None
        self.pending = 0

    def upload(self, content_type, data):
        self.posts.append("attachment/UGQA")
        message = BytesParser(policy=policy.default).parsebytes(
            b"Content-Type: " + content_type.encode("ascii") + b"\r\n\r\n" + data)
        check(message.get_content_type() == "multipart/form-data" and message.is_multipart(),
              "Expected multipart/form-data")
        result = []
        for part in message.iter_parts():
            check(part.get_content_disposition() == "form-data"
                  and part.get_param("name", header="content-disposition") == "file[]", "Wrong upload field")
            name = part.get_filename()
            check_public(name)
            check("/" not in name and "\\" not in name, "Unexpected path in filename")
            check(name in self.evidence, f"Unrecognized attachment {name}")
            tc, job, digest = self.evidence[name]
            check(name not in self.uploaded, f"Duplicate attachment {name}")
            raw = part.get_payload(decode=True)
            if digest is None:
                check(name.endswith(".txt") and part.get_content_type() == "text/plain", "Wrong log format")
                text = raw.decode("utf-8-sig")
                check_public(text)
                check(tc in text and job in text and len(text) > 50, "Missing failure log detail")
            else:
                check(name.endswith(".png") and part.get_content_type() == "image/png"
                      and sha256(raw).digest() == digest, "Wrong screenshot or altered bytes")
            # Use service-generated identifiers, independent of content digests and positions.
            item = dict(hash=f"{5000 + len(self.uploaded):040x}", file=name,
                        mime=part.get_content_type(), size=len(raw))
            self.uploaded[name] = item
            # The upload reply omits size. Check the sender does not rely on order.
            result.insert(0, dict(hash=item["hash"], filename=name, mime=item["mime"]))
        check(result, "Empty file upload")
        return result

    def get(self, route, query):
        self.reads.append(route)
        if route == "project/UGQA":
            return dict(code="UGQA", title="Unity QA")
        if route == "suite/UGQA":
            return page(self.suites, query)
        if route == "case/UGQA":
            return page(self.unrelated + self.cases, query)
        if route == "run/UGQA":
            search = query.get("search", [""])[0]
            return page([r for r in self.runs if search in r["title"]], query)
        if route == "run/UGQA/71":
            check(query.get("include") == ["cases"], "Missing run membership query")
            if self.pending:
                self.pending -= 1
                return dict(self.runs[0], status=0, status_text="in_progress")
            return self.runs[0]
        if route == "result/UGQA":
            check(query.get("run") == ["71"], "Results must be scoped to this run")
            items = self.results
            if self.fault in ("missing-attachment", "wrong-hash"):
                items = [dict(row, attachments=list(row["attachments"])) for row in self.results]
                files = next(row["attachments"] for row in items if row["attachments"])
                if self.fault == "missing-attachment":
                    files.pop()
                else:
                    files[0] = dict(files[0], hash="f" * 32)
            # Live v1 result records omit "hash". The URL includes it as a path segment.
            items = [dict(row, attachments=[
                dict(filename=f["file"], size=f["size"], mime=f["mime"],
                     url=f'https://app.qase.io/v1/attachments/{f["hash"]}/{f["file"]}?signature=mock')
                for f in reversed(row["attachments"])]) for row in items]
            return page(items, query)
        raise AssertionError("Unexpected GET " + route)

    def post(self, route, body):
        self.posts.append(route)
        if route == "suite/UGQA":
            check(re.search("[가-힣]", body["title"]), "Expected Korean suite title")
            sid = 200 + len(self.suites)
            self.suites.append(dict(body, id=sid))
            return {"id": sid}
        if route == "case/UGQA/bulk":
            cases = body["cases"]
            check(isinstance(cases, list) and cases, "Expected nonempty cases array")
            ids = []
            for item in cases:
                check(type(item["suite_id"]) is int and item["suite_id"] in {s["id"] for s in self.suites},
                      "Unknown suite")
                check(re.match(r"^\[[\w.-]+\] .*?[가-힣]", item["title"]), "Expected [TC-ID] Korean title")
                check(type(item.get("isManual")) is int and item["isManual"] == 0
                      and item["steps_type"] == "classic", "Qase bulk expects numeric isManual=0")
                check(item["preconditions"] and isinstance(item["steps"], list) and item["steps"][0]["action"]
                      and item["steps"][0]["expected_result"], "Missing test conditions or steps")
                tc = item["title"].split("]")[0][1:]
                group = next(s["title"] for s in self.suites if s["id"] == item["suite_id"])
                check((group == "Unity QA · 메인 시나리오 연동 테스트") == (tc in LINKED or tc == "E2E-01"),
                      f"Wrong journey membership for {tc}")
                check((group == "Unity QA · 독립 기능 테스트") == (tc in CONDITIONS),
                      f"Wrong independent membership for {tc}")
                if tc == "AI-04":
                    check("지급" in item["preconditions"], "The current AI-04 starts with Key2")
                if tc == "AI-05":
                    check("0.64" in item["steps"][0]["action"], "Missing neutral platform check")
                if tc == "AI-06":
                    check("사격 보조" not in item["steps"][0]["action"], "Unexpected aim assist in AI-06")
                ids.append(500 + len(self.cases))
                self.cases.append(dict(item, id=ids[-1]))
            return {"ids": ids}
        if route == "run/UGQA":
            ids = body["cases"]
            check(self.batch in body["title"], "Batch ID missing from run title")
            check(isinstance(ids, list) and all(type(i) is int for i in ids)
                  and sorted(ids) == [c["id"] for c in self.cases], "Wrong run membership")
            self.runs.append(dict(body, id=71, status=0, status_text="in_progress",
                                  cases=ids + ([1234567] if self.fault == "wrong-run" else [])))
            return {"id": 71}
        if route == "result/UGQA/71/bulk":
            check(self.uploaded.keys() == self.evidence.keys(), "Incomplete evidence before result submission")
            values = body["results"]
            check(isinstance(values, list) and 1 <= len(values) <= 200, "Invalid results array")
            for item in values:
                cid = item["case_id"]
                check(type(cid) is int, "case_id must be a number")
                tc = next(c for c in self.cases if c["id"] == cid)["title"].split("]")[0][1:]
                check(item["status"] == self.expected[tc], f"{tc} status mismatch")
                check(type(item["time_ms"]) is int and item["time_ms"] == self.times[tc], f"{tc} clock mismatch")
                comment = item["comment"]
                check(isinstance(comment, str) and tc in comment and self.batch in comment, f"{tc} comment")
                check(item.get("defect") is False, f"{tc} must not create defects automatically")
                labels = {"PM-03": ("KeyFirst", "KeyReturn"), "TC-BOX-001": ("Box1", "Box2", "Box3"),
                          "E2E-01": ("best-9034.pt", "1배속")}
                if tc in self.shared:
                    labels["PM-03"] = ("Key1",) if "Key1 " in comment else ("E2E-01",)
                    labels["AI-04"] = ("아이템 지급 없음",)
                    labels["AI-06"] = ("사격 보조 없음",)
                elif tc in CONDITIONS and (self.shared == LINKED or set(self.expected) == set(CONDITIONS)):
                    method = ("가상 키보드" in comment and "ONNX" not in comment and "조작 보조 사용" not in comment
                              if self.keyboard else "ONNX" in comment)
                    check("독립 기능 테스트" in comment and method and "E2E-01" not in comment
                          and all(job in comment for job in CONDITIONS[tc]), f"{tc} independent evidence")
                check(all(label in comment for label in labels.get(tc, ())), f"{tc} missing evidence")
                hashes = item.get("attachments", [])
                files = [file for name, file in self.uploaded.items() if self.evidence[name][0] == tc]
                check(isinstance(hashes, list) and sorted(hashes) == sorted(file["hash"] for file in files),
                      f"{tc} attachments missing, duplicated or linked to the wrong result")
                check(item["status"] == "failed" or not hashes, "Attachments on a passing case")
                self.results.append(dict(item, run_id=71, hash=f"{cid:032x}",
                                         time_spent_ms=item["time_ms"], attachments=files))
            if self.fault == "wrong-status":
                row = self.results[0]
                row["status"] = "passed" if row["status"] == "failed" else "failed"
            if self.fault == "wrong-time":
                self.results[0]["time_spent_ms"] += 10
            return {"count": len(values)}
        if route == "run/UGQA/71/complete":
            failed = "failed" in self.expected.values()
            self.runs[0].update(status=2 if failed else 1, status_text="failed" if failed else "passed")
            if self.fault == "slow-queue":
                self.pending = 14
                return {"id": 71, "completion": "pending_complete"}
            return {"id": 71, "completion": self.runs[0]["status_text"]}
        raise AssertionError("Unexpected POST " + route)


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"  # Accept Expect: 100-continue on file uploads.

    def log_message(self, *args):
        pass

    def handle_request(self):
        store = self.server.store
        try:
            url = urlsplit(self.path)
            check(self.headers.get("Token") == TOKEN, "Wrong API token header")
            check(url.path.startswith("/v1/") and TOKEN not in self.path, "Invalid request URL")
            route = url.path[4:]
            code = 200
            if store.fault == 401 or (store.fault == 429 and route == "result/UGQA/71/bulk"):
                code = store.fault
                reply = dict(status=False, errorMessage="Mock rejection")
            elif self.command == "GET":
                reply = dict(status=True, result=store.get(route, parse_qs(url.query)))
            elif route == "attachment/UGQA":
                raw = self.rfile.read(int(self.headers["Content-Length"]))
                reply = dict(status=True, result=store.upload(self.headers["Content-Type"], raw))
            else:
                data = self.rfile.read(int(self.headers.get("Content-Length", 0))).decode("utf-8-sig")
                check_public(data)
                reply = dict(status=True, result=store.post(route, json.loads(data or "{}")))
        except Exception as exc:
            store.errors.append(repr(exc))
            code, reply = 400, dict(status=False, errorMessage="Bad request")
        payload = json.dumps(reply, ensure_ascii=False).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.send_header("Connection", "close")
        self.end_headers()
        self.wfile.write(payload)

    do_GET = do_POST = handle_request


def run_local(*args, **settings):
    env = {k: v for k, v in os.environ.items() if "QASE" not in k.upper()}
    # Avoid importing PS 7 modules into the 5.1 child when launched from pwsh.
    env.update(PSModulePath=str(POWERSHELL.parent / "Modules"), NO_PROXY="127.0.0.1", **settings)
    return subprocess.run([str(POWERSHELL), "-NoProfile", "-NonInteractive", "-ExecutionPolicy",
                           "RemoteSigned", *args], cwd=REPO, env=env, capture_output=True,
                          text=True, encoding="utf-8", errors="replace", timeout=60)


def invoke(server, summary, state, expected_errors=()):
    proc = run_local("-EncodedCommand", base64.b64encode(SCRIPT.encode("utf-16le")).decode(),
                     QA_TEST_SUMMARY=str(summary), QA_TEST_URL=f"http://127.0.0.1:{server.server_port}/v1/",
                     QA_TEST_STATE=str(state), QA_TEST_QUEUE="1" if server.store.fault == "slow-queue" else "0")
    check(not server.store.errors, str(server.store.errors))
    check(TOKEN not in proc.stdout + proc.stderr, "Token leaked to console")
    if expected_errors:
        check(proc.returncode != 0 and any(code in proc.stderr for code in expected_errors),
              f"Expected {expected_errors}, got {proc.returncode}: {proc.stderr}")
        return
    check(proc.returncode == 0, proc.stderr)
    counts = Counter(server.store.expected.values())
    result = json.loads(proc.stdout)
    check(result["project"] == "UGQA" and result["run_id"] == 71, "Wrong run receipt")
    check(result["total"] == len(server.store.expected)
          and all(result[key] == counts[key] for key in ("passed", "failed", "blocked", "skipped")), "Wrong totals")
    check(result.get("attachments", 0) == len(server.store.evidence), "Wrong verified attachment count")


def add_privacy_probe(source, dest):
    text = source.read_text(encoding="utf-8-sig")
    probe = "[Message]\nAuthorization: Bearer qa-test-sensitive\nC:\\Users\\qa-test-sensitive\\trace\n"
    dest.write_text(text.replace("[Message]\n", probe), encoding="utf-8-sig")


def sample_summary(temp):
    out = temp / "sample"
    proc = run_local("-File", "Tools/New-QASample.ps1", "-OutputDirectory", str(out))
    check(proc.returncode == 0, proc.stderr)
    summary = out / "All/summary.json"
    batch = json.loads(summary.read_text(encoding="utf-8-sig"))
    check(batch.get("synthetic") is True and batch["suite"] == "All", "Expected synthetic All report")
    # A passing TC must not upload stale attachments left by a previous failure.
    stale = summary.parent / "Failures/E2E-01/Journey"
    stale.mkdir(parents=True)
    (stale / "error.log").write_text("qa-test-sensitive", encoding="utf-8")
    for log in summary.parent.glob("Failures/TC-BOX-001/Box*/error.log"):
        add_privacy_probe(log, log)
    return summary


def privacy_fixture(summary, temp):
    """Add privacy probes to temporary logs only. Keep original images and results intact."""
    if json.loads(summary.read_text(encoding="utf-8-sig"))["suite"] != "Box":
        return summary
    root = temp / summary.parent.name
    root.mkdir()
    shutil.copyfile(summary, root / "summary.json")
    for name in ("Box1", "Box2", "Box3"):
        (root / name).mkdir()
        for filename in ("Results.xml", "run.json"):
            shutil.copyfile(summary.parent / name / filename, root / name / filename)
        job = Path("Failures") / "TC-BOX-001" / name
        for filename in ("failure.png", "before.png", "error.log", "capture.txt"):
            original = summary.parent / job / filename
            if not original.is_file():
                continue
            copy = root / job / filename
            copy.parent.mkdir(parents=True, exist_ok=True)
            if filename == "error.log":
                add_privacy_probe(original, copy)
            else:
                shutil.copyfile(original, copy)
    return root / "summary.json"


def test(summary, state):
    supplied = summary is not None
    summary = privacy_fixture(summary.resolve(), state.parent) if supplied else sample_summary(state.parent)
    expected = expected_from_xml(summary)
    if not supplied:
        _, outcomes, _, files = expected
        check(len(outcomes) == 57 and outcomes["E2E-01"] == "passed" and outcomes["TC-BOX-001"] == "failed",
              "Expected 57 sample cases including a passed journey and a failed box test")
        check(all(any(name.endswith(suffix) for name in files)
                  for suffix in ("_before.png", "_failure.png", "_error.txt")), "Missing sample evidence")
    with ThreadingHTTPServer(("127.0.0.1", 0), Handler) as server:
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            batch = json.loads(summary.read_text(encoding="utf-8-sig"))
            options = dict(shared=set(batch.get("journeyChecks", [])), keyboard=batch.get("conditionInput")=="Keyboard")
            server.store = store = FakeQase(*expected, **options)
            invoke(server, summary, state / "valid")
            total = len(store.expected)
            # A current Journey or Conditions run fits entirely within one suite.
            # A historical journey with all twelve observations spans both.
            check(len(store.suites) == {57: 5, 13: 2}.get(total, 1), "Wrong suite count")
            check(sorted(c["title"].split("]")[0][1:] for c in store.cases) == sorted(store.expected),
                  "Wrong or duplicate TC IDs")
            check(sorted(r["case_id"] for r in store.results) == [c["id"] for c in store.cases],
                  "Missing or duplicate submitted results")
            check(len(store.runs) == 1 and store.runs[0]["status"] in (1, 2), "Run not complete")
            check("result/UGQA" in store.reads and "run/UGQA/71" in store.reads, "Missing read-back")
            print(f"OK XML -> local HTTP: {total} TC, {dict(Counter(store.expected.values()))}")
            if store.evidence:
                print(f"OK {len(store.uploaded)} attachments: screenshot bytes, log privacy, per-TC hashes")
            writes = len(store.posts)
            # Put the matching cases on the next page. A second click must resolve
            # existing IDs without updating any unrelated tests or posting twice.
            store.unrelated = [dict(id=i, title=f"Unrelated {i}", suite_id=None) for i in range(1, 101)]
            invoke(server, summary, state / "valid")
            check(len(store.posts) == writes, "Duplicate submission on second click")
            print("OK pagination, second click added no writes")
            if store.evidence:
                for fault in ("missing-attachment", "wrong-hash"):
                    store.fault = fault
                    invoke(server, summary, state / "valid", ("ATTACHMENT_VERIFY",))
                    check(len(store.posts) == writes, f"Unexpected writes for {fault}")
                    print(f"OK rejected {fault} on read-back")
                store.fault = None
            # Simulate a lost HTTP acknowledgement after the server accepted results.
            directory = state / "lost-ack"
            directory.mkdir()
            receipt = directory / f"UGQA-{store.batch}.json"
            saved = json.loads((state / "valid" / receipt.name).read_text(encoding="utf-8-sig"))
            receipt.write_text(json.dumps(dict(saved, state="submitting")), encoding="utf-8")
            store.runs[0].update(status=0, status_text="in_progress")
            old_id = store.results[0]["case_id"]
            store.results[0]["case_id"] = 777777
            invoke(server, summary, directory, ("VERIFY",))
            check(len(store.posts) == writes, "Closed an unrelated run")
            store.results[0]["case_id"] = old_id
            invoke(server, summary, directory)
            check(store.posts[writes:] == ["run/UGQA/71/complete"], "Duplicated lost-ack POST")
            print("OK recovery compares case IDs before completion, no duplicate POST")
            server.store = FakeQase(*expected, **options)
            server.store.fault = "slow-queue"
            invoke(server, summary, state / "slow")
            check(server.store.posts.count("result/UGQA/71/bulk") == 1
                  and server.store.posts.count("run/UGQA/71/complete") == 1, "Duplicate queued submission")
            print("OK slow bulk processing, polled until completion without resubmission")
            for fault, errors in [(401, ("AUTH",)), (429, ("RATE_LIMIT",)), ("wrong-status", ("VERIFY",)),
                                  ("wrong-run", ("VERIFY",)), ("wrong-time", ("VERIFY",))]:
                server.store = FakeQase(*expected, **options)
                server.store.fault = fault
                invoke(server, summary, state / str(fault), errors)
                print(f"OK rejected {fault}")
                if fault == "wrong-run":
                    check(not server.store.results, "Uploaded results to a run with unrelated cases")
                if fault == 429:
                    check(len(server.store.runs) == 1 and not server.store.results, "Results should be pending")
                    uploaded = len(server.store.uploaded)
                    check(uploaded == len(server.store.evidence), "Expected uploads before rate-limited results")
                    server.store.fault = None
                    invoke(server, summary, state / str(fault))
                    check(len(server.store.runs) == 1 and len(server.store.results) == total, "Duplicate on retry")
                    check(uploaded == len(server.store.uploaded), "Duplicate uploads after HTTP 429")
                    print("OK retry after 429 resumed the same run and reused uploaded files")
            check(all(TOKEN.encode() not in path.read_bytes() for path in state.rglob("*") if path.is_file()),
                  "Token persisted in local state")
        finally:
            server.shutdown()
            thread.join()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--summary", type=Path)
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="qase-offline-") as scratch:
        test(args.summary, Path(scratch) / "receipts")
