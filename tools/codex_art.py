"""Codex 이미지 생성 다리 (Claude가 프롬프트를 쓰고 Codex 내장 image_gen이 그린다).

표준 라이브러리만 사용한다. 프로젝트 루트에서 실행한다.

  python tools/codex_art.py next-id
  python tools/codex_art.py generate ART-0050 [--count 2]
  python tools/codex_art.py status ART-0050
  python tools/codex_art.py adopt ART-0050 [--candidate 1]
  python tools/codex_art.py ledger   (art_jobs.json 의 ledger_status 로 관리대장·고지만 다시 씀)

요청 목록은 tools/art_jobs.json (mvp_art_jobs.json과 같은 형식)에 둔다.
후보는 Temp/codex_art/<ID>/ 에 모이고, adopt 해야 ThirdParty/Generated/<ID>/ 와
게임 경로(job.path)에 들어간다. 규칙: docs/에셋 생성 규칙.md
"""
from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import os
import pathlib
import re
import shutil
import struct
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parents[1]
JOBS = ROOT / "tools/art_jobs.json"
WORK = ROOT / "Temp/codex_art"
GEN_HOME = pathlib.Path(os.environ.get("CODEX_HOME", pathlib.Path.home() / ".codex")) / "generated_images"
LEDGER = ROOT / "docs/리소스 관리대장.md"
NOTICES = ROOT / "THIRD_PARTY_NOTICES.txt"
TERMS_DIR = ROOT / "ThirdParty/Generated/ART-0001/terms"
TERM_FILES = ["openai_terms_of_use_20261125.html", "openai_service_terms_20261125.html"]

WRAPPER = """너는 Unity 2D 게임 프로젝트의 이미지 생성 단계만 맡는다.
내장 이미지 생성 도구(image_gen)로 아래 요청에 맞는 이미지를 정확히 {count}장 만든다.

규칙:
- 저장소의 파일을 만들거나 고치지 않는다. 셸 명령도 실행하지 않는다.
- 코드로 그린 그림, 다른 도구, 다운로드 같은 대체 수단을 쓰지 않는다. image_gen이 실패하면 실패했다고만 답한다.
- 첨부 이미지는 참고 자료다. 역할은 요청문에 적힌 대로만 쓴다.
- 이미지 안에 실제 UI 글자, 숫자, 가격, 차트, 로고, 워터마크를 그리지 않는다(요청문이 명시한 글자만 예외).
- {alpha_rule}
- 목표 크기 {w}x{h} (비율 {ratio}). 도구가 정확한 크기를 지원하지 않으면 가장 가까운 비율을 고르고 찌그러뜨리지 않는다.
- 끝나면 생성한 이미지 파일의 절대 경로만 한 줄에 하나씩 답한다.

요청 ({asset_id} / {key} / {kind}):
{prompt}
"""


def now() -> str:
    return dt.datetime.now().astimezone().isoformat(timespec="seconds")


def sha(path: pathlib.Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read_json(path: pathlib.Path, default):
    if not path.exists():
        return default
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write_json(path: pathlib.Path, value) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def png_info(path: pathlib.Path):
    blob = path.read_bytes()[:32]
    if blob[:8] != b"\x89PNG\r\n\x1a\n":
        return None
    w, h = struct.unpack(">II", blob[16:24])
    return {"size": [w, h], "color_type": blob[25], "alpha": blob[25] in (4, 6)}


def load_jobs():
    return read_json(JOBS, [])


def find_job(asset_id: str):
    for j in load_jobs():
        if j["id"] == asset_id:
            return j
    raise SystemExit(f"{asset_id} 요청이 tools/art_jobs.json 에 없습니다.")


def save_job(job) -> None:
    jobs = load_jobs()
    for i, j in enumerate(jobs):
        if j["id"] == job["id"]:
            jobs[i] = job
            break
    else:
        jobs.append(job)
    write_json(JOBS, jobs)


def codex_exe() -> str:
    found = shutil.which("codex")
    if found:
        return found
    default = pathlib.Path.home() / "AppData/Local/Programs/OpenAI/Codex/bin/codex.exe"
    if default.exists():
        return str(default)
    raise SystemExit("codex 실행 파일을 찾지 못했습니다.")


def ratio(w: int, h: int) -> str:
    from math import gcd
    g = gcd(w, h)
    return f"{w // g}:{h // g}"


def cmd_next_id(_args) -> None:
    nums = [int(m.group(1)) for p in (ROOT / "ThirdParty/Generated").iterdir()
            if (m := re.fullmatch(r"ART-(\d{4})", p.name))]
    nums += [int(j["id"][4:]) for j in load_jobs() if re.fullmatch(r"ART-\d{4}", j["id"])]
    print(f"ART-{(max(nums) if nums else 0) + 1:04d}")


def cmd_generate(args) -> None:
    job = find_job(args.asset_id)
    out = WORK / job["id"]
    out.mkdir(parents=True, exist_ok=True)
    for old in out.glob("candidate_*.png"):
        old.unlink()
    w, h = job["target"]
    alpha_rule = ("배경은 완전히 투명한 RGBA PNG로 만든다. 체크무늬나 단색 배경을 그리지 않는다."
                  if job.get("alpha") else "불투명한 배경으로 만든다.")
    prompt = WRAPPER.format(count=args.count, alpha_rule=alpha_rule, w=w, h=h, ratio=ratio(w, h),
                            asset_id=job["id"], key=job["key"], kind=job["kind"], prompt=job["prompt"])
    (out / "codex_prompt.txt").write_text(prompt, encoding="utf-8")
    status = {"asset_id": job["id"], "state": "running", "started": now(), "count": args.count, "candidates": []}
    write_json(out / "status.json", status)

    cmd = [codex_exe(), "exec", "-s", "read-only", "--enable", "prefer_mxc",
           "-c", 'windows.sandbox="mxc"', "-c", 'model_reasoning_effort="medium"',
           "--color", "never", "--skip-git-repo-check", "-C", str(ROOT),
           "-o", str(out / "last_message.txt")]
    for ref in job.get("references", []):
        cmd += ["-i", str(ROOT / ref)]
    cmd.append("-")

    start = time.time() - 2
    env = dict(os.environ, PYTHONUTF8="1")
    try:
        with open(out / "codex.log", "w", encoding="utf-8", errors="replace") as log:
            proc = subprocess.run(cmd, input=prompt.encode("utf-8"), stdout=log, stderr=subprocess.STDOUT,
                                  cwd=ROOT, env=env, timeout=args.timeout)
        code = proc.returncode
    except subprocess.TimeoutExpired:
        code = "timeout"

    # Codex가 답한 경로를 우선 쓰고, 없을 때만 시작 이후 생성된 파일을 찾는다(동시 실행 섞임 방지).
    found = []
    if (out / "last_message.txt").exists():
        for line in (out / "last_message.txt").read_text(encoding="utf-8", errors="replace").splitlines():
            p = pathlib.Path(line.strip().strip("`").strip())
            if p.suffix.lower() == ".png" and p.exists() and p not in found:
                found.append(p)
    if not found:
        found = sorted((p for p in GEN_HOME.rglob("*.png") if p.stat().st_mtime >= start), key=lambda p: p.stat().st_mtime)
    for i, src in enumerate(found, 1):
        dst = out / f"candidate_{i:02d}.png"
        shutil.copy2(src, dst)
        info = png_info(dst) or {}
        status["candidates"].append({"index": i, "file": dst.relative_to(ROOT).as_posix(), "source": str(src),
                                     "size": info.get("size"), "alpha": info.get("alpha"),
                                     "alpha_ok": (not job.get("alpha")) or bool(info.get("alpha"))})
    status.update(state="done" if found else "failed", finished=now(), exit_code=code)
    write_json(out / "status.json", status)
    print(json.dumps(status, ensure_ascii=False, indent=2))


def cmd_status(args) -> None:
    print((WORK / args.asset_id / "status.json").read_text(encoding="utf-8"))


def ledger_block(jobs) -> str:
    rows = ["## Codex 생성 아트 (codex_art.py)", "",
            "Claude가 요청을 작성하고 Codex 내장 image_gen으로 생성한 뒤 채택한 파일이다. 생성 후보이며 외형 승인·출시 권리 확인과 구분한다. 원본·프롬프트·참조·해시는 각 ID의 provenance.json에 있다.", "",
            "보관은 장면에 연결하지 않고 후보로 남긴 파일이다.", "",
            "| ID | 키 | 프로젝트 파일 | 실제 원본 | 상태 |", "| --- | --- | --- | --- | --- |"]
    for j in jobs:
        if j.get("status") != "adopted":
            continue
        size = j.get("actual_size") or ["?", "?"]
        rows.append(f'| {j["id"]} | {j["key"]} | `{j["path"]}` | {size[0]}×{size[1]} | {j.get("ledger_status", "검토 후보")} |')
    return "\n".join(rows)


def replace_section(path: pathlib.Path, marker: str, text: str, md: bool) -> None:
    old = path.read_text(encoding="utf-8-sig")
    start, end = (f"<!-- {marker}_BEGIN -->", f"<!-- {marker}_END -->") if md else (f"{marker}_BEGIN", f"{marker}_END")
    block = start + "\n" + text.rstrip() + "\n" + end
    if start in old:
        a, b = old.index(start), old.index(end) + len(end)
        old = old[:a] + block + old[b:]
    else:
        old = old.rstrip() + "\n\n" + block + "\n"
    path.write_text(old, encoding="utf-8", newline="\n")


def refresh_ledger() -> None:
    jobs = load_jobs()
    replace_section(LEDGER, "CODEX_ART", ledger_block(jobs), md=True)
    adopted = [j for j in jobs if j.get("status") == "adopted"]
    notice = ("Development art candidates generated with Codex built-in image_gen, requested via tools/codex_art.py.\n"
              + "\n".join(f'{j["id"]}: {j["path"]}' for j in adopted)
              + "\nOriginal output, exact prompt, references and hashes: ThirdParty/Generated/<AssetID>/provenance.json\n"
              "Release clearance is not established.")
    replace_section(NOTICES, "\nCODEX_ART", notice, md=False)


def cmd_ledger(_args) -> None:
    refresh_ledger()
    print("ledger refreshed")


def cmd_adopt(args) -> None:
    job = find_job(args.asset_id)
    status = read_json(WORK / job["id"] / "status.json", None)
    if not status or not status.get("candidates"):
        raise SystemExit("채택할 후보가 없습니다. generate 를 먼저 실행하세요.")
    cand = next((c for c in status["candidates"] if c["index"] == args.candidate), None)
    if not cand:
        raise SystemExit(f"후보 {args.candidate} 이(가) 없습니다.")
    src = ROOT / cand["file"]
    info = png_info(src)
    if job.get("alpha") and not info["alpha"]:
        raise SystemExit("투명 배경이 필요한데 후보에 알파 채널이 없습니다.")

    target = ROOT / job["path"]
    if target.exists() and sha(target) != sha(src) and not args.overwrite:
        raise SystemExit(f"{job['path']} 이(가) 이미 있습니다. 새 버전 파일명을 쓰거나 --overwrite 를 주세요.")
    folder = ROOT / "ThirdParty/Generated" / job["id"]
    folder.mkdir(parents=True, exist_ok=True)
    original = folder / "generated_original.png"
    shutil.copy2(src, original)
    (folder / "prompt.txt").write_text(job["prompt"], encoding="utf-8")
    shutil.copy2(WORK / job["id"] / "codex_prompt.txt", folder / "codex_request.txt")
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(src, target)

    refs = [{"file": f, "sha256": sha(ROOT / f)} for f in job.get("references", [])]
    terms = [{"file": (TERMS_DIR / n).relative_to(ROOT).as_posix(), "sha256": sha(TERMS_DIR / n)}
             for n in TERM_FILES if (TERMS_DIR / n).exists()]
    record = {
        "asset_id": job["id"], "key": job["key"], "status": "review_candidate",
        "created_on": status["started"][:10], "purpose": job["kind"], "target_size_px": job["target"],
        "actual_generated_size_px": info["size"], "transparent_background_requested": bool(job.get("alpha")),
        "png_color_type": info["color_type"], "alpha_channel_present": info["alpha"],
        "tool": "Codex built-in image_gen (codex exec, requested by Claude via tools/codex_art.py)",
        "model": None, "seed": None,
        "reference_files_and_hashes": refs, "prompt_file": "prompt.txt", "prompt_sha256": sha(folder / "prompt.txt"),
        "codex_request_file": "codex_request.txt",
        "original_file": "generated_original.png", "original_sha256": sha(original),
        "generator_saved_output": cand["source"], "candidate_index": cand["index"],
        "candidates_generated": len(status["candidates"]),
        "project_file": job["path"], "project_sha256": sha(target),
        "transformations": [], "terms_evidence": terms,
        "terms_note": "Reuses the tool terms archived on 2026-11-25 for ART-0001; no new legal clearance claimed.",
        "release_clearance": "not established; development candidate",
        "review_notes": ["Native output retained; no enlargement, retouch or color-profile conversion.",
                         "Appearance is a generated proposal, not automatic user approval."] + job.get("review_notes", []),
    }
    write_json(folder / "provenance.json", record)

    job.update(status="adopted", actual_size=info["size"], adopted_on=now()[:10], source=cand["source"])
    save_job(job)
    refresh_ledger()
    print(json.dumps({"adopted": job["id"], "path": job["path"], "size": info["size"], "alpha": info["alpha"]}, ensure_ascii=False))


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("next-id").set_defaults(fn=cmd_next_id)
    sub.add_parser("ledger").set_defaults(fn=cmd_ledger)
    g = sub.add_parser("generate"); g.add_argument("asset_id"); g.add_argument("--count", type=int, default=1)
    g.add_argument("--timeout", type=int, default=900); g.set_defaults(fn=cmd_generate)
    s = sub.add_parser("status"); s.add_argument("asset_id"); s.set_defaults(fn=cmd_status)
    a = sub.add_parser("adopt"); a.add_argument("asset_id"); a.add_argument("--candidate", type=int, default=1)
    a.add_argument("--overwrite", action="store_true"); a.set_defaults(fn=cmd_adopt)
    args = ap.parse_args()
    args.fn(args)


if __name__ == "__main__":
    main()
