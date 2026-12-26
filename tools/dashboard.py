"""Renders artifacts/dashboard/index.html. See tools/dashboard.sh."""

import html
import json
import pathlib
import shutil
import subprocess
import time

ROOT = pathlib.Path(__file__).resolve().parents[1]
OUT = ROOT / "artifacts/dashboard"
CHECKS = ROOT / "artifacts/checks"
REFRESH_SECONDS = 5
LANE_LIMIT = 8
CLAUDE = pathlib.Path.home() / ".claude"
# An agent that wrote nothing for so long was interrupted. One command may take up to an hour.
AGENT_SILENCE_SECONDS = 3600
GIB = 1024**3
LANES = [
    ("running", "Üzerinde çalışılan"),
    ("waiting", "Bekleyen"),
    ("planned", "Planlanan"),
    ("done", "Tamamlanan"),
]
LABELS = dict(LANES)
SYMBOLS = {"done": "✓", "running": "●", "waiting": "!", "planned": ""}
CHECK_NAMES = {
    "build": "Derleme",
    "lint": "Biçim ve lint",
    "unit": "Birim ve mimari testleri",
    "integration": "Entegrasyon testleri",
    "web": "Web testleri",
    "browser": "Tarayıcı testleri",
    "deployment": "Temiz kurulum testi",
    "recovery": "Yedek ve geri yükleme provası",
}


def text(value: object) -> str:
    return html.escape(str(value))


def output(*command: str) -> str:
    return subprocess.run(command, capture_output=True, text=True, check=False).stdout.strip()


def ring(percent: int, size: int, width: int) -> str:
    radius = (size - width) / 2
    around = 2 * 3.14159 * radius
    circle = f'<circle cx="{size / 2}" cy="{size / 2}" r="{radius}" fill="none" stroke="currentColor" stroke-width="{width}"'
    arc = (
        f'{circle} stroke-linecap="round" stroke-dasharray="{around * percent / 100} {around}" '
        f'transform="rotate(-90 {size / 2} {size / 2})"/>'
        if percent
        else ""
    )
    return (
        f'<svg class="ring" width="{size}" height="{size}" role="img" aria-label="Yüzde {percent}">'
        f'{circle} stroke-opacity=".2"/>{arc}'
        f'<text x="50%" y="50%" text-anchor="middle" dominant-baseline="central">%{percent}</text></svg>'
    )


def done(items: list[dict]) -> int:
    return sum(item["status"] == "done" for item in items)


def finished(item: dict) -> float:
    """1 for finished work. A card with parts counts with the share of its finished parts."""
    parts = item.get("parts", [])
    return 1 if item["status"] == "done" else done(parts) / len(parts) if parts else 0


def share(items: list[dict]) -> int:
    return round(100 * sum(map(finished, items)) / len(items))


def lane(key: str, title: str, items: list[dict]) -> str:
    rows = "".join(
        f"<li><b>{text(item['name'])}</b><span>{text(item.get('note') or item['phase'])}</span></li>" for item in items[:LANE_LIMIT]
    )
    more = f'<p class="more">ve {len(items) - LANE_LIMIT} iş daha</p>' if len(items) > LANE_LIMIT else ""
    return f'<div class="panel lane {key}"><h3>{title}<span>{len(items)}</span></h3><ul>{rows or "<li>Yok</li>"}</ul>{more}</div>'


def check_card(name: str, title: str) -> str:
    """A check runs while a program has its log open. Its result file holds the exit code."""
    log, result = CHECKS / f"{name}.log", CHECKS / f"{name}.exit"
    if log.exists() and output("lsof", "-t", str(log)):
        badge, state = "live", "çalışıyor"
    elif not result.exists():
        badge, state = "idle", "sonuç yok"
    elif result.read_text().strip() == "0":
        badge, state = "ok", "geçti"
    else:
        badge, state = "bad", "hata var"
    when = time.strftime("%d.%m %H:%M", time.localtime(log.stat().st_mtime)) if log.exists() else "yok"
    return f'<div class="panel check"><h3>{title}<span class="badge {badge}">{state}</span></h3><p>Son kayıt: {when}</p></div>'


def phase_card(phase: dict) -> str:
    tasks = phase["tasks"]
    steps = "".join(
        f'<li class="step {task["status"]}"><span class="dot">{SYMBOLS[task["status"]]}</span>{text(task["name"])}</li>' for task in tasks
    )
    state = "done" if done(tasks) == len(tasks) else "active" if any(task["status"] != "planned" for task in tasks) else "idle"
    return (
        f'<div class="panel phase {state}"><header>{ring(share(tasks), 54, 6)}<div><h3>{text(phase["name"])}</h3>'
        f"<p>{done(tasks)} / {len(tasks)} {text(phase['unit'])}</p></div></header><ul>{steps}</ul></div>"
    )


def result_rows(phase: dict) -> str:
    tasks = phase["tasks"]
    rows = (
        f'<tr class="group"><th scope="row">{text(phase["name"])}</th><td>{len(tasks)} {text(phase["unit"])}</td>'
        f"<td>{done(tasks)}</td><td>{text(phase['actual'])}</td></tr>"
    )
    if any(task["status"] != "planned" for task in tasks):
        rows += "".join(
            f'<tr><th scope="row">{text(task["name"])}</th><td>{text(task["plan"])}</td>'
            f'<td><span class="state {task["status"]}">{LABELS[task["status"]]}</span></td><td>{text(task.get("actual", ""))}</td></tr>'
            for task in tasks
        )
    return rows + "".join(result_rows(card) for card in split_cards(phase))


def split_cards(phase: dict) -> list[dict]:
    """The cards of a phase whose parts are listed one by one."""
    return [{**task, "unit": "iş", "tasks": task["parts"]} for task in phase["tasks"] if task.get("parts")]


def works(transcript: pathlib.Path, meta: dict) -> bool:
    """An agent is at work until its record says that it finished. An interrupted one only falls silent."""
    return not meta.get("finished") and time.time() - transcript.stat().st_mtime < AGENT_SILENCE_SECONDS


def open_sessions() -> list[dict]:
    """The Claude sessions of this computer whose process is alive, each with its agents at work."""
    sessions = []
    for path in sorted((CLAUDE / "sessions").glob("*.json")):
        session = json.loads(path.read_text())
        if not output("ps", "-p", str(session["pid"]), "-o", "pid="):
            continue
        agents = []
        for transcript in (CLAUDE / "projects").glob(f"*/{session['sessionId']}/subagents/*.jsonl"):
            record = transcript.with_suffix(".meta.json")
            meta = json.loads(record.read_text()) if record.exists() else {}
            if works(transcript, meta):
                agents.append({**meta, "since": transcript.stat().st_mtime})
        sessions.append({**session, "agents": agents})
    return sessions


def session_card(session: dict) -> str:
    badge, state = ("live", "çalışıyor") if session.get("status") == "busy" else ("idle", "bekliyor")
    rows = "".join(
        f"<li><b>{text(agent.get('description', 'Agent'))}</b><span>{text(agent.get('agentType', ''))} · "
        f"son hareket {time.strftime('%H:%M:%S', time.localtime(agent['since']))}</span></li>"
        for agent in session["agents"]
    )
    return (
        f'<div class="panel lane check"><h3>{text(pathlib.Path(session["cwd"]).name)}<span class="badge {badge}">{state}</span></h3>'
        f"<p>{text(session.get('name', ''))}</p><p>Çalışan agent: <b>{len(session['agents'])}</b></p><ul>{rows}</ul></div>"
    )


def repository() -> str:
    git = ["git", "-C", str(ROOT)]
    changed = len(output(*git, "status", "--porcelain").splitlines())
    remote = output(*git, "remote") or "yok, her şey yerelde"
    return (
        f'<div class="panel"><h3>Depo</h3><p>Dal: <b>{text(output(*git, "branch", "--show-current"))}</b></p>'
        f"<p>Commit sayısı: <b>{text(output(*git, 'rev-list', '--count', 'HEAD'))}</b></p>"
        f"<p>Commit edilmemiş dosya: <b>{changed}</b></p><p>Uzak depo: <b>{text(remote)}</b></p>"
        f"<p>Son commit: {text(output(*git, 'log', '-1', '--format=%h %s'))}</p></div>"
    )


def main() -> None:
    status = json.loads((OUT / "status.json").read_text())
    phases = status["phases"]
    tasks = [{**task, "phase": phase["name"]} for phase in phases for task in phase["tasks"]]
    lanes = {key: [task for task in tasks if task["status"] == key] for key, _ in LANES}
    lanes["done"].reverse()  # The newest finished work first.
    # The first phase is one card that is split into tasks. Every other task is a card of its own.
    foundation, *others = phases
    current = [card for phase in phases for card in split_cards(phase) if card["status"] == "running"]
    cards = 1 + sum(len(phase["tasks"]) for phase in others)
    cards_done = (done(foundation["tasks"]) == len(foundation["tasks"])) + sum(done(phase["tasks"]) for phase in others)

    board = "".join(lane(key, title, lanes[key]) for key, title in LANES)
    checks = "".join(check_card(name, title) for name, title in CHECK_NAMES.items())
    open_points = "".join(f"<li>{text(point)}</li>" for point in status["open"])
    sessions = open_sessions()
    agents = sum(len(session["agents"]) for session in sessions)
    page = f"""<!DOCTYPE html>
<html lang="tr"><head><meta charset="utf-8"><meta http-equiv="refresh" content="{REFRESH_SECONDS}">
<meta name="viewport" content="width=device-width, initial-scale=1"><title>ProteoFM · Proje durumu</title>
<style>{(ROOT / "tools/dashboard.css").read_text()}</style></head><body><main>
<section class="hero">{ring(round(100 * cards_done / cards), 92, 9)}
<div><h1>ProteoFM</h1><p>{text(status["headline"])}</p></div>
<div class="chips"><span>Çalışan agent <b>{agents}</b></span><span>Açık oturum <b>{len(sessions)}</b></span>
<span>Kart <b>{cards_done} / {cards}</b></span>
<span>{text(foundation["name"])} <b>{done(foundation["tasks"])} / {len(foundation["tasks"])} görev</b></span></div></section>
<h2>Oturumlar ve agent'lar</h2><div class="grid small">{"".join(map(session_card, sessions))}</div>
<h2>Süren kart</h2><div class="grid phases">{"".join(phase_card(card) for card in current)}</div>
<h2>İşler</h2><div class="grid board">{board}</div>
<h2>Son kontroller</h2><div class="grid small">{checks}</div>
<h2>Fazlar</h2><div class="grid phases">{"".join(phase_card(phase) for phase in phases)}</div>
<h2>Planlanan ve gerçekleşen</h2><div class="panel table"><table><thead><tr><th scope="col">Faz veya görev</th>
<th scope="col">Planlanan</th><th scope="col">Tamamlanan</th><th scope="col">Gerçekleşen</th></tr></thead>
<tbody>{"".join(result_rows(phase) for phase in phases)}</tbody></table></div>
<h2>Açık noktalar, depo ve makine</h2><div class="grid phases"><div class="panel"><h3>Denenmeyen veya eksik</h3>
<ul class="open">{open_points}</ul></div>{repository()}
<div class="panel"><h3>Makine</h3><p>Boş disk: <b>{shutil.disk_usage(ROOT).free // GIB} GB</b></p></div></div>
<footer>Son yenileme {time.strftime("%H:%M:%S")} · İş listesi {text(status["updated"])} tarihli</footer>
</main></body></html>"""
    temporary = OUT / "index.tmp"
    temporary.write_text(page)
    temporary.replace(OUT / "index.html")


main()
