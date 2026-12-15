# /// script
# requires-python = ">=3.12"
# dependencies = ["pillow>=11", "pymupdf>=1.24"]
# ///
"""Records and builds the silent videos (P20 part 4; docs/report/video-commands.md, "Recording with scripts").

  uv run scripts/video/video.py record phase-1 [shot …]   record every shot (or the ones named), in order
  uv run scripts/video/video.py record phase-1 --from s   resume: shot s and everything after it
  uv run scripts/video/video.py build phase-1             captions on, clips joined → video-out/phase-1.mp4 + its .srt

scripts/video/<video>.json lists the shots in play order:
  {"title": "1 · One command starts everything"}             a title card (3 s, or "seconds")
  {"web": "p1-ui"}                                            browser shot, src/Scraper.Web/video/*.video.ts
  {"tape": "p1-start"}                                        terminal shot, scripts/video/tapes/p1-start.tape (VHS)
  {"still": "docs/benchmark/scaling.png", "seconds": 12,      an image held on screen, with its captions
   "captions": [[0, 6, "…"], …]}                             (a PDF: add "page", and "clip": [x0, y0, x1, y1] in points)
  {"run": "<bash>"}                                           off camera, before the next shot (full recordings only)
A web or tape shot may add "with": {<another web or tape shot>}, recorded at the same time and played right after.
Captions come from the shots: web shots log them (<shot>.json), tapes have "# caption: …" and "# quiet" comments.
"""
import json
import re
import subprocess
import sys
import textwrap
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = ROOT / "scripts/video"
OUT = ROOT / "video-out"
W, H, FPS = 1920, 1080, 30
FONT = "/System/Library/Fonts/SFNS.ttf"  # macOS; has → and ·
WRAP = 42           # characters a line, as in the .srt files (at most 2 lines)
READING = 15        # characters a second a viewer can read; slower captions get a warning
TERMINAL_BG = "f5f5f5"  # VHS's "Github" theme (tapes/setup.tape)
LIMIT = 600         # seconds: the brief's 10-minute limit


def run(*cmd: str, cwd: Path = ROOT) -> None:
    subprocess.run(cmd, cwd=cwd, check=True)


def duration(path: Path) -> float:
    out = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(path)],
                         capture_output=True, text=True, check=True).stdout.strip()
    if out == "N/A":  # Playwright's webm has no duration in its header: count it from the stream
        out = subprocess.run(["ffprobe", "-v", "error", "-count_packets", "-select_streams", "v:0", "-show_entries",
                              "stream=nb_read_packets,r_frame_rate", "-of", "json", str(path)],
                             capture_output=True, text=True, check=True).stdout
        s = json.loads(out)["streams"][0]
        num, den = s["r_frame_rate"].split("/")
        return int(s["nb_read_packets"]) * int(den) / int(num)
    return float(out)


def shots(video: str) -> list[dict]:
    return json.loads((HERE / f"{video}.json").read_text())["shots"]


# ---------- record ----------

def record_web(video: str, name: str) -> subprocess.Popen:
    return subprocess.Popen(["pnpm", "video", "-g", f"{name}$"], cwd=ROOT / "src/Scraper.Web")


def record_tape(video: str, name: str) -> subprocess.Popen:
    (OUT / video).mkdir(parents=True, exist_ok=True)
    return subprocess.Popen(["vhs", "-q", "-o", str(OUT / video / f"{name}.mp4"), str(HERE / "tapes" / f"{name}.tape")],
                            cwd=ROOT)


def start(video: str, shot: dict) -> subprocess.Popen:
    return record_web(video, shot["web"]) if "web" in shot else record_tape(video, shot["tape"])


def record(video: str, only: list[str]) -> None:
    todo = shots(video)
    if only[:1] == ["--from"]:  # resume a recording: that shot and everything after it, off-camera steps included
        first = next(i for i, s in enumerate(todo) if only[1] in (s.get("web"), s.get("tape")))
        todo, only = todo[first:], []
    for shot in todo:
        if "run" in shot:
            if not only:
                print(f"== off camera: {shot['run']}", flush=True)
                run("bash", "-c", shot["run"])
            continue
        if "title" in shot or "still" in shot:
            continue
        together = [shot] + ([shot["with"]] if "with" in shot else [])
        names = [s.get("web") or s.get("tape") for s in together]
        if only and not set(names) & set(only):
            continue
        print(f"== recording {' with '.join(names)}", flush=True)
        procs = [start(video, s) for s in together]
        if any(p.wait() for p in procs):
            sys.exit(f"recording {' with '.join(names)} failed")


# ---------- captions ----------

def tape_captions(tape: Path, actual: float) -> list[dict]:
    """Times the tape's "# caption:" comments from its own typing and sleeps, scaled to the clip's real length."""
    speed, t, visible, marks = 0.05, 0.0, True, []
    seconds = lambda v: float(v[:-2]) / 1000 if v.endswith("ms") else float(v.rstrip("s"))
    lines = tape.read_text().splitlines()
    while any(line.startswith("Source ") for line in lines):  # inline sourced tapes (setup.tape), as VHS does
        i = next(i for i, line in enumerate(lines) if line.startswith("Source "))
        lines[i:i + 1] = (ROOT / lines[i].split(" ", 1)[1]).read_text().splitlines()
    for line in lines:
        line = line.strip()
        if m := re.match(r"# caption: (.+)", line):
            marks.append((t, m[1]))
        elif line == "# quiet":
            marks.append((t, None))
        elif m := re.match(r"Set TypingSpeed (\S+)", line):
            speed = seconds(m[1])
        elif line in ("Hide", "Show"):
            visible = line == "Show"
        elif not visible:
            continue
        elif m := re.match(r"Type(?:@(\S+))? ([\"'`])(.*)\2$", line):
            t += len(m[3]) * (seconds(m[1]) if m[1] else speed)
        elif m := re.match(r"Sleep (\S+)", line):
            t += seconds(m[1])
        elif line.startswith("Wait"):
            sys.exit(f"{tape.name}: Wait while shown makes the captions' times unknown; Hide first")
        elif m := re.match(r"(Enter|Backspace|Tab|Space|Up|Down|Left|Right|Ctrl\+\S+)(?:@(\S+))?(?: (\d+))?$", line):
            t += int(m[3] or 1) * (seconds(m[2]) if m[2] else speed)
    scale = actual / t if t else 1
    caps = []
    for i, (start, text) in enumerate(marks):
        if text is not None:
            end = marks[i + 1][0] if i + 1 < len(marks) else t
            caps.append({"start": start * scale, "end": end * scale, "text": text})
    return caps


def caption_png(text: str, path: Path, title: bool = False) -> None:
    from PIL import Image, ImageDraw, ImageFont
    img = Image.new("RGBA", (W, H), (32, 52, 66, 255) if title else (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    font = ImageFont.truetype(FONT, 72 if title else 46)
    lines = textwrap.wrap(text, 30 if title else WRAP)
    lh, pad = (96 if title else 60), 22
    if title:
        y0 = (H - lh * len(lines)) / 2
    else:
        tw = max(d.textlength(line, font=font) for line in lines)
        bh = lh * len(lines) + pad * 2
        x0, y0 = (W - tw) / 2 - pad * 1.5, H - 70 - bh
        d.rounded_rectangle([x0, y0, W - x0, y0 + bh], 14, fill=(0, 0, 0, 190))
        y0 += pad
    for i, line in enumerate(lines):
        d.text(((W - d.textlength(line, font=font)) / 2, y0 + i * lh), line, font=font, fill="white")
    img.save(path)


# ---------- build ----------

def speed_up(fast: list, caps: list[dict], length: float) -> tuple[str, list[dict]]:
    """The clip's filter, with the [start, end, factor] intervals played faster; the captions' times follow."""
    if not fast:
        return f"[0:v]scale={W}:{H},fps={FPS}", caps
    pieces, t = [], 0.0
    for start, end, factor in sorted(fast):
        pieces += [(t, start, 1), (start, end, factor)]
        t = end
    pieces.append((t, length, 1))

    def at(x: float) -> float:  # a time in the recording → its time in the video
        return sum((min(x, b) - a) / f for a, b, f in pieces if x > a)

    split = f"[0:v]scale={W}:{H},split={len(pieces)}" + "".join(f"[p{i}]" for i in range(len(pieces)))
    trims = [f"[p{i}]trim=start={a:.3f}:end={b:.3f},setpts=(PTS-STARTPTS)/{f}[q{i}]" for i, (a, b, f) in enumerate(pieces)]
    joined = "".join(f"[q{i}]" for i in range(len(pieces))) + f"concat=n={len(pieces)}:v=1:a=0,fps={FPS}"
    return ";".join([split, *trims, joined]), [{**c, "start": at(c["start"]), "end": at(c["end"])} for c in caps]


def build_clip(video: str, i: int, shot: dict, work: Path) -> tuple[Path, list[dict]]:
    """One shot → a 1920×1080, 30 fps clip with its captions drawn on; returns it and its captions."""
    clip = work / f"{i:02d}.mp4"
    if "title" in shot:
        png = work / f"{i:02d}-title.png"
        caption_png(shot["title"], png, title=True)
        secs = shot.get("seconds", max(3, round(len(shot["title"]) / READING + 1, 1)))
        run("ffmpeg", "-v", "error", "-y", "-loop", "1", "-t", str(secs), "-i", str(png), "-r", str(FPS),
            "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "18", str(clip))
        return clip, [{"start": 0, "end": secs, "text": shot["title"]}]
    if "still" in shot:
        source, secs = ROOT / shot["still"], shot["seconds"]
        if "page" in shot:  # a page of a PDF (the report), cropped to "clip" and drawn sharp at the frame's size
            import pymupdf
            page = pymupdf.open(source)[shot["page"] - 1]
            rect = pymupdf.Rect(*shot.get("clip", page.rect))
            zoom = min((W - 120) / rect.width, (H - 120) / rect.height)
            source = work / f"{i:02d}-page.png"
            page.get_pixmap(matrix=pymupdf.Matrix(zoom, zoom), clip=rect).save(source)
        caps = [{"start": a, "end": b, "text": c} for a, b, c in shot.get("captions", [])]
        inputs = ["-loop", "1", "-t", str(secs), "-i", str(source)]
        base = f"[0:v]scale={W}:{H}:force_original_aspect_ratio=decrease,pad={W}:{H}:(ow-iw)/2:(oh-ih)/2:white,fps={FPS}"
    else:
        name = shot.get("web") or shot["tape"]
        source = OUT / video / (f"{name}.webm" if "web" in shot else f"{name}.mp4")
        actual = duration(source)
        log = json.loads((OUT / video / f"{name}.json").read_text()) if "web" in shot else {}
        caps = log["captions"] if log else tape_captions(HERE / "tapes" / f"{name}.tape", actual)
        inputs = ["-i", str(source)]
        base, caps = speed_up(log.get("fast", []), caps, actual)
        if "tape" in shot:  # 1920×880: a band below the terminal, in its background colour, for the captions
            base = f"[0:v]pad={W}:{H}:0:0:color=0x{TERMINAL_BG},fps={FPS}"
    graph, last = [base + "[v0]"], "v0"
    caps = [c for c in caps if c["end"] - c["start"] >= 0.5]  # shorter: a flash nobody reads (a wait that ended at once)
    for j, cap in enumerate(caps):
        png = work / f"{i:02d}-{j:02d}.png"
        caption_png(cap["text"], png)
        inputs += ["-i", str(png)]
        graph.append(f"[{last}][{j + 1}:v]overlay=0:0:enable='between(t,{cap['start']:.2f},{cap['end']:.2f})'[v{j + 1}]")
        last = f"v{j + 1}"
    run("ffmpeg", "-v", "error", "-y", *inputs, "-filter_complex", ";".join(graph), "-map", f"[{last}]", "-an",
        "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "18", "-r", str(FPS), str(clip))
    return clip, caps


def srt_time(t: float) -> str:
    ms = round(t * 1000)
    return f"{ms // 3_600_000:02d}:{ms // 60_000 % 60:02d}:{ms // 1000 % 60:02d},{ms % 1000:03d}"


def build(video: str) -> None:
    config = json.loads((HERE / f"{video}.json").read_text())
    work = OUT / video / "build"
    work.mkdir(parents=True, exist_ok=True)
    clips, captions, offset = [], [], 0.0
    for shot in (s for s in config["shots"] if "run" not in s):
        for part in [shot] + ([shot["with"]] if "with" in shot else []):
            clip, caps = build_clip(video, len(clips), part, work)
            clips.append(clip)
            captions += [{**c, "start": c["start"] + offset, "end": c["end"] + offset} for c in caps]
            offset += duration(clip)
    (work / "list.txt").write_text("".join(f"file '{c}'\n" for c in clips))
    final = OUT / f"{video}.mp4"
    run("ffmpeg", "-v", "error", "-y", "-f", "concat", "-safe", "0", "-i", str(work / "list.txt"), "-c", "copy", str(final))
    srt = ROOT / config["srt"]
    srt.write_text("\n".join(
        f"{n}\n{srt_time(c['start'])} --> {srt_time(c['end'])}\n" + "\n".join(textwrap.wrap(c["text"], WRAP)) + "\n"
        for n, c in enumerate(captions, 1)))
    for c in captions:
        if len(c["text"]) / (c["end"] - c["start"]) > READING:
            print(f"warning: short caption at {srt_time(c['start'])}: {c['text']!r}")
    total = duration(final)
    print(f"{final.relative_to(ROOT)}: {int(total // 60)}:{total % 60:04.1f}, {len(clips)} clips, {len(captions)} captions;"
          f" {srt.relative_to(ROOT)} written")
    if total > LIMIT:
        sys.exit(f"FAIL: longer than {LIMIT // 60}:00")


if __name__ == "__main__":
    if len(sys.argv) < 3 or sys.argv[1] not in ("record", "build"):
        sys.exit(__doc__)
    record(sys.argv[2], sys.argv[3:]) if sys.argv[1] == "record" else build(sys.argv[2])
