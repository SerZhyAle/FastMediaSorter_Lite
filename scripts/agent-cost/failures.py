"""Exact counts of the recurring failure classes (hook refusals, sleep polls, command not found, quoting errors).
Usage: python -I failures.py <transcript-root>
(part of scripts/agent-cost, see README.md)
"""
import json, os, re, sys
from collections import Counter

ROOT = sys.argv[1]
c = Counter()
cmd_not_found = Counter()
hook_names = Counter()
def _list_jsonl_files(root: str) -> list[str]:
    """List *.jsonl files under root via `filedo list`, falling back to os.walk."""
    import datetime, shutil, subprocess, time
    if not os.path.isdir(root):
        return []
    t0 = time.perf_counter()
    stats_log = os.environ.get("FILEDO_CLI_STATS_LOG") or ""
    mode, reason, exit_code, ok = "fallback", "disabled", 0, False
    files: list[str] = []
    root_abs = os.path.abspath(root)
    if os.environ.get("FILEDO_CLI_DISABLE") != "1":
        raw_candidates = [
            os.environ.get("FILEDO_CLI_EXE") or "",
            shutil.which("filedo.exe") or "",
            shutil.which("filedo") or "",
            r"C:\GD\tc\SZA\_APP\filedo.exe",
        ]
        exe = next(
            (c for c in raw_candidates if c and os.path.isfile(c) and (os.name != "nt" or c.lower().endswith(".exe"))),
            None,
        )
        if not exe:
            reason = "exe-missing"
        else:
            reason = "filedo-error"
            try:
                proc = subprocess.run(
                    [exe, "list", root_abs, "--name", "*.jsonl", "--type", "file", "nohist", "--json"],
                    capture_output=True, text=True, encoding="utf-8", errors="replace", check=False,
                )
                exit_code = proc.returncode
                lines = [ln.strip() for ln in proc.stdout.splitlines() if ln.strip()]
                if proc.returncode == 0 and lines and lines[-1].startswith("{"):
                    payload = json.loads(lines[-1])
                    if payload.get("exitCode", proc.returncode) == 0:
                        data = payload.get("data") or {}
                        entries = data.get("files") if "files" in data else data.get("entries")
                        if isinstance(entries, list):
                            files = [
                                os.path.normpath(os.path.join(root, str(e["path"]).replace("/", os.sep)))
                                for e in entries
                                if isinstance(e, dict) and e.get("path") and str(e["path"]).endswith(".jsonl")
                            ]
                            mode, reason, ok = "filedo", "", True
            except Exception:
                exit_code = -1
    if not ok:
        files = []
        for dp, dn, fn in os.walk(root):
            for f in fn:
                if f.endswith(".jsonl"):
                    files.append(os.path.join(dp, f))
        exit_code, ok = 0, True
    if stats_log:
        try:
            row = {
                "timestampUtc": datetime.datetime.now(datetime.timezone.utc).isoformat().replace("+00:00", "Z"),
                "operation": "list-files",
                "caller": os.path.basename(__file__),
                "mode": mode,
                "fallbackReason": reason,
                "elapsedMs": round((time.perf_counter() - t0) * 1000.0, 3),
                "exitCode": exit_code,
                "ok": ok,
                "itemCount": len(files),
                "target": root_abs,
            }
            parent = os.path.dirname(stats_log)
            if parent:
                os.makedirs(parent, exist_ok=True)
            with open(stats_log, "a", encoding="utf-8", newline="\n") as sf:
                sf.write(json.dumps(row, ensure_ascii=False) + "\n")
        except Exception:
            pass
    return files


for path in _list_jsonl_files(ROOT):
    if True:
        uses = {}
        with open(path, encoding="utf-8", errors="replace") as fh:
            for line in fh:
                if '"tool_result"' not in line and '"tool_use"' not in line:
                    continue
                try:
                    e = json.loads(line)
                except ValueError:
                    continue
                m = e.get("message") or {}
                content = m.get("content")
                if not isinstance(content, list):
                    continue
                for b in content:
                    if not isinstance(b, dict):
                        continue
                    if b.get("type") == "tool_use":
                        uses[b.get("id")] = b.get("name")
                    elif b.get("type") == "tool_result" and b.get("is_error"):
                        body = b.get("content")
                        if isinstance(body, list):
                            body = "\n".join(x.get("text", "") for x in body if isinstance(x, dict))
                        body = body or ""
                        tool = uses.get(b.get("tool_use_id"), "?")
                        if re.search(r"Blocked: (sleep|Start-Sleep)", body):
                            c["sleep-poll refused"] += 1
                        elif "hook error" in body or "Blocked by" in body:
                            c["hook refusal (all)"] += 1
                            mm = re.search(r"Blocked by ([\w\- ]+?)( \(|:)", body)
                            hook_names[mm.group(1).strip() if mm else "other"] += 1
                        elif "command not found" in body:
                            c["bash: command not found"] += 1
                            mm = re.search(r"(\S+): command not found", body)
                            cmd_not_found[mm.group(1) if mm else "?"] += 1
                        elif "unexpected EOF" in body or "unexpected token" in body or "syntax error" in body:
                            c["bash: quoting/syntax error"] += 1
                        elif "is blocked. This path is protected" in body:
                            c["Remove-Item protected-path guard"] += 1
                        elif "has been denied" in body:
                            c["permission denied (git rewind etc.)"] += 1
                        elif "exceeds maximum allowed tokens" in body:
                            c["read too large"] += 1
                        elif "String to replace not found" in body:
                            c["edit: no match"] += 1
                        elif "MSB1009" in body:
                            c["dotnet: project file missing"] += 1
print(json.dumps({"counts": c, "command_not_found": cmd_not_found.most_common(10), "hooks": hook_names.most_common(10)}, indent=1))
