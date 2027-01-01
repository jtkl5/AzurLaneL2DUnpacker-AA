"""Decode an Azur Lane CRI cue sheet into one PCM WAV per named cue."""
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import wave


DECODER = Path(__file__).resolve().parent / "vgmstream" / "vgmstream-cli.exe"


def decode(bank: Path, folder: Path) -> dict[str, Path]:
    # The CLI dispatches ACB files by extension. Numeric output names keep file
    # creation separate from bank-supplied cue names until validation succeeds.
    with bank.open("rb") as stream:
        if stream.read(4) != b"@UTF":
            raise ValueError("无法识别语音包，请选择 cue 目录下的 cv-*.b 文件。")
    if not DECODER.is_file():
        raise FileNotFoundError("缺少语音解码组件 vgmstream-cli.exe。")
    shutil.copyfile(bank, folder / "voice.acb")
    result = subprocess.run(
        [str(DECODER), "-I", "-i", "-W", "1", "-s", "1", "-S", "0",
         "-o", "track_?s.wav", "voice.acb"],
        cwd=folder, capture_output=True, creationflags=subprocess.CREATE_NO_WINDOW,
        timeout=180,
    )
    if result.returncode:
        detail = result.stderr.decode("utf-8", errors="replace").strip()[:300]
        raise ValueError(f"语音解码失败，返回码 {result.returncode}。{detail}")
    tracks = [json.loads(line) for line in result.stdout.splitlines() if line.startswith(b"{")]
    if not tracks or len(tracks) != tracks[0]["streamInfo"]["total"]:
        raise ValueError("语音包未能完整解码，请检查游戏内语音资源。")

    cues = {}
    for number, track in enumerate(tracks, 1):
        info = track["streamInfo"]
        if info["index"] != number:
            raise ValueError(f"语音包缺少第 {number} 条音轨。")
        path = folder / f"track_{number}.wav"
        with wave.open(str(path), "rb") as audio:
            samples = audio.getnframes()
            if samples < 1 or samples != track["playSamples"] or audio.getsampwidth() != 2:
                raise ValueError(f"第 {number} 条语音解码不完整。")
            audio.setpos(samples - 1)
            if len(audio.readframes(1)) != 2 * audio.getnchannels():
                raise ValueError(f"第 {number} 条语音写入不完整。")
        # Multiple CRI cues may point to the same underlying waveform.
        for cue in (info.get("name") or "").split(";"):
            cue = cue.strip().lower()
            if not re.fullmatch(r"[a-z0-9_][a-z0-9_-]{0,126}", cue) or Path(cue).is_reserved():
                continue
            if re.search(r"(?:^|_)asmr(?:$|[_-])", cue):
                continue
            cues.setdefault(cue, path)
    if not cues:
        raise ValueError("语音包缺少可用的台词名称。")
    return cues


def extract(bank: Path, output: Path) -> None:
    output.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".decode-", dir=output) as temp:
        folder = Path(temp)
        cues = decode(bank, folder)
        for name, source in cues.items():
            staged = folder / "pending.wav"
            shutil.copyfile(source, staged)
            staged.replace(output / (name + ".wav"))
        print(json.dumps(sorted(cues)))


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit("用法：extract_voice.py <语音包.b> <输出目录>")
    try:
        extract(Path(sys.argv[1]), Path(sys.argv[2]))
    except (OSError, ValueError, KeyError, EOFError, wave.Error, subprocess.TimeoutExpired) as error:
        sys.exit("导出角色语音失败。" + str(error))
