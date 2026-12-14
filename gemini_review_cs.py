"""Invoke Google Gemini API (google-genai) to audit DesktopBar C# 5 sources."""

from __future__ import annotations

from pathlib import Path
import sys
from google import genai

BASE_DIR = Path(__file__).resolve().parent
SRC_FILES = [
    "src/BarConfig.cs",
    "src/DesktopModel.cs",
    "src/FileOps.cs",
    "src/ShellInterop.cs",
    "src/BarForm.cs",
    "src/SettingsForm.cs",
    "src/Program.cs",
]
MODELS = ["gemini-4-carbon", "gemini-4-neon", "gemini-4-hydrogen"]


def build_prompt() -> str:
    parts = [f"### File: {rel}\n```csharp\n{(BASE_DIR / rel).read_text(encoding='utf-8')}\n```" for rel in SRC_FILES]
    return (
        "Review this native 64-bit Windows Forms (.NET Framework 4.8, C# 5 ONLY) top desktop toolbar (`DesktopBar.exe`) that replaces Linkbar.\n"
        "Key capabilities:\n"
        "1. One `BarForm` per connected `Screen` (supports negative monitor coordinates & Per-Monitor-V2 DPI), auto-hide via 3px center trigger strip (`CornerLeftGap` / `CornerRightGap`) + true fullscreen check.\n"
        "2. 1-step direct drag out of toolbar into WeChat / Chrome / Word / any app via `SHDoDragDrop` + `IShellItemArray::BindToHandler(BHID_DataObject)` sending REAL files (`.docx`, `.pdf`, folders, `.lnk`).\n"
        "3. Dragging onto a folder icon inside the toolbar moves the real item into that folder; dragging between icons reorders across all monitors.\n"
        "4. Real-time `DesktopWatcher` sync + right-click delete to Recycle Bin.\n\n"
        "Audit strictly for:\n"
        "A. GDI / `HICON` / COM pointer / `Bitmap` / `Font` / `ContextMenuStrip` leaks.\n"
        "B. WinForms `SHDoDragDrop` + `AllowDrop` re-entrancy, focus/activation (`WS_EX_NOACTIVATE`), or `OnPollTick` auto-hide edge cases during drag-and-drop.\n"
        "C. Multi-monitor DPI, `Screen` bounds, `Show`/`TopMost` Z-order, or `TransparentBackground` hit-testing pitfalls.\n"
        "D. File-move / Recycle Bin safety, C# 5 compatibility, and concrete high-impact fixes.\n\n"
        "Provide concise prioritized findings (Critical / High / Medium / Low) with exact file & method names.\n\n"
        + "\n\n".join(parts)
    )


def main() -> int:
    client = genai.Client()
    prompt = build_prompt()
    sys_inst = "You are a principal Windows Win32/WinForms/COM engineer. Focus on leaks, drag-drop correctness, multi-monitor DPI, and data safety."
    last_err: Exception | None = None
    for model in MODELS:
        try:
            print(f"Requesting Gemini review with model={model} ...", flush=True)
            inter = client.interactions.create(model=model, input=prompt, system_instruction=sys_inst, store=False)
            text = inter.output_text or ""
            if not text.strip():
                raise RuntimeError(f"Empty output from {model}")
            out_path = BASE_DIR / "GEMINI_REVIEW.md"
            out_path.write_text(f"# Gemini API Code Review (DesktopBar C#)\n\n- Model: `{model}`\n\n---\n\n{text}\n", encoding="utf-8")
            print(f"Saved review to {out_path} ({len(text)} chars)")
            return 0
        except Exception as exc:
            last_err = exc
            print(f"Model {model} failed: {exc}", file=sys.stderr)
    print(f"All models failed: {last_err}", file=sys.stderr)
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
