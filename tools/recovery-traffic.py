#!/usr/bin/env python3
"""Works like people while tools/test-recovery.sh makes a backup, and says afterwards what they noticed.

  recovery-traffic.py work <log> <stop file>       settings come as JSON on standard input
  recovery-traffic.py confirmed <log> <time>       the work orders that were confirmed until then, as SQL values
  recovery-traffic.py summary <log> <time>         JSON: longest gap, longest answer, refused calls, later writes
"""
import datetime
import json
import pathlib
import ssl
import sys
import time
import urllib.error
import urllib.request

PAUSE = 0.2
FILE_EVERY = 5
LIMIT = 60


def work(log, stop):
    settings = json.load(sys.stdin)
    trust = ssl.create_default_context(cafile=settings["authority"])
    lines = [line.removeprefix("#HttpOnly_").rstrip("\n").split("\t")
             for line in pathlib.Path(settings["cookies"]).read_text().splitlines()]
    cookies = "; ".join(f"{line[5]}={line[6]}" for line in lines if len(line) == 7)
    proof = pathlib.Path(settings["form"]).read_text().strip()
    document = pathlib.Path(settings["file"]).read_bytes()

    def call(kind, method, path, body, content_type):
        request = urllib.request.Request(settings["organization"] + path, data=body, method=method, headers={
            "Cookie": cookies, "X-CSRF-TOKEN": proof, "Content-Type": content_type})
        start = time.time()
        try:
            with urllib.request.urlopen(request, timeout=LIMIT, context=trust) as answer:
                code, content = answer.status, answer.read()
        except urllib.error.HTTPError as error:
            code, content = error.code, b""
        except OSError as error:
            print(f"{kind}: {error}", file=sys.stderr)
            code, content = 0, b""
        made = json.loads(content)["id"] if content and code < 300 else None
        with open(log, "a", encoding="utf-8") as target:
            print(json.dumps({"kind": kind, "start": start, "end": time.time(), "status": code, "id": made}), file=target)
        return made

    number, before = 0, None
    while not pathlib.Path(stop).exists():
        number += 1
        call("work", "POST", "/work-orders", json.dumps({
            "facilityId": settings["facility"], "workTypeId": settings["type"], "priority": "Low",
            "title": f"Traffic {number}", "description": "Made while the backup runs.",
            "locationId": None, "assetId": None, "categoryId": None, "dueAt": None, "estimateMinutes": None,
            "remindAt": None, "assignment": None}).encode(), "application/json")
        if number % FILE_EVERY == 0:
            made = call("file", "POST", f"/assets/{settings['asset']}/files?name=traffic.pdf", document, "application/pdf")
            if before:
                call("delete", "DELETE", f"/files/{before}", None, "application/json")
            before = made
        time.sleep(PAUSE)


def read(log):
    return [json.loads(line) for line in pathlib.Path(log).read_text(encoding="utf-8").splitlines()]


def moment(text):
    return datetime.datetime.fromisoformat(text.replace("Z", "+00:00")).timestamp()


def is_confirmed(call):
    return 200 <= call["status"] < 300


def confirmed(log, until):
    calls = [call for call in read(log) if call["kind"] == "work" and is_confirmed(call) and call["end"] <= moment(until)]
    print(",".join(f"('{call['id']}'::uuid)" for call in calls))


def summary(log, until):
    calls = read(log)
    answers = [call["end"] for call in calls if is_confirmed(call)]
    print(json.dumps({
        "calls": len(calls),
        "refused": sum(not is_confirmed(call) for call in calls),
        "gap": round(max((later - sooner for sooner, later in zip(answers, answers[1:])), default=0), 1),
        "answer": round(max(call["end"] - call["start"] for call in calls), 1),
        "later": sum(is_confirmed(call) and call["end"] > moment(until) for call in calls),
    }))


if __name__ == "__main__":
    {"work": work, "confirmed": confirmed, "summary": summary}[sys.argv[1]](*sys.argv[2:])
