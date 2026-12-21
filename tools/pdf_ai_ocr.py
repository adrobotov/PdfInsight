#!/usr/bin/env python3
"""
Page-by-page AI OCR: render PDF pages to PNG, send each to Ollama vision model,
assemble a consolidated Markdown file.

Usage:
    python pdf_ai_ocr.py <input.pdf> <output.md> [--model qwen4:latest] [--dpi 150] [--start N] [--end N] [--concurrency 2]
"""

import argparse
import base64
import json
import os
import subprocess
import sys
import time
import urllib.request
import urllib.error
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path
from dataclasses import dataclass, field
from typing import Optional

# Force unbuffered output for real-time progress visibility
if hasattr(sys.stdout, 'reconfigure'):
    sys.stdout.reconfigure(line_buffering=True)
else:
    sys.stdout = os.fdopen(sys.stdout.fileno(), 'w', buffering=1)


OLLAMA_URL = os.environ.get("OLLAMA_URL", "http://127.0.0.1:11434")


@dataclass
class OcrResult:
    page: int
    markdown: str
    elapsed: float
    error: Optional[str] = None


def run_pdftoppm(pdf_path: str, output_dir: str, dpi: int, start_page: int, end_page: int) -> list[str]:
    """Render PDF pages to PNG using pdftoppm. Returns list of PNG paths."""
    os.makedirs(output_dir, exist_ok=True)
    
    # pdftoppm uses -f (first) and -l (last) for page range
    cmd = [
        "pdftoppm",
        "-png",
        "-r", str(dpi),
        "-f", str(start_page),
        "-l", str(end_page),
        pdf_path,
        os.path.join(output_dir, "page")
    ]
    
    print(f"[pdftoppm] Rendering pages {start_page}-{end_page} at {dpi} DPI...")
    result = subprocess.run(cmd, capture_output=True, text=True, timeout=300)
    
    if result.returncode != 0:
        print(f"[pdftoppm] stderr: {result.stderr}", file=sys.stderr)
        # pdftoppm might succeed with warnings; check if files were created
        pass
    
    # Collect output files
    pngs = sorted(Path(output_dir).glob("page-*.png"))
    print(f"[pdftoppm] Generated {len(pngs)} PNG files")
    return [str(p) for p in pngs]


def ocr_image_base64(
    image_path: str,
    model: str,
    instruction: str = (
        "You are an OCR engine. Transcribe the entire visible content of this "
        "document page as Markdown.\n\n"
        "Rules:\n"
        "1. Output only the transcribed content: no preamble, explanations, or comments.\n"
        "2. Preserve the reading order: top to bottom, left to right; in multi-column "
        "layouts, finish one column before the next.\n"
        "3. Keep the original language and exact wording. Do not translate, summarise, "
        "or paraphrase.\n"
        "4. Reproduce headings with Markdown levels (#, ##, ###) matching their visual "
        "hierarchy.\n"
        "5. Render tables as Markdown tables with a header row and a \"| --- |\" separator, "
        "keeping every column and every row.\n"
        "6. Render mathematical formulas as LaTeX: inline $...$, display $$...$$.\n"
        "7. Preserve lists (bullets and numbering) and code blocks.\n"
        "8. Transcribe text exactly as printed; if a word is illegible, give your best "
        "reading without inventing content."
    ),
    timeout: int = 600
) -> str:
    """Send a PNG to Ollama and return the model's text response."""
    
    with open(image_path, "rb") as f:
        img_b64 = base64.b64encode(f.read()).decode("ascii")
    
    payload = json.dumps({
        "model": model,
        "prompt": instruction,
        "images": [img_b64],
        "stream": False,
        "options": {
            "num_predict": 4096,
            "temperature": 0.1,
        }
    }).encode("utf-8")
    
    req = urllib.request.Request(
        f"{OLLAMA_URL}/api/generate",
        data=payload,
        headers={"Content-Type": "application/json"}
    )
    
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            data = json.loads(resp.read().decode("utf-8"))
            return data.get("response", "").strip()
    except urllib.error.HTTPError as e:
        error_msg = f"[ERROR: HTTP {e.code}: {e.read().decode('utf-8', errors='replace')[:500]}]"
        print(error_msg, file=sys.stderr, flush=True)
        return error_msg
    except Exception as e:
        error_msg = f"[ERROR: {str(e)}]"
        print(error_msg, file=sys.stderr, flush=True)
        return error_msg


def ocr_single_page(
    page_num: int,
    png_path: str,
    model: str,
    instruction: str
) -> OcrResult:
    """OCR a single page and return the result."""
    start = time.time()
    try:
        text = ocr_image_base64(png_path, model, instruction)
        elapsed = time.time() - start
        return OcrResult(page=page_num, markdown=text, elapsed=elapsed)
    except Exception as e:
        return OcrResult(page=page_num, markdown="", elapsed=time.time() - start, error=str(e))


def main():
    parser = argparse.ArgumentParser(description="Page-by-page AI OCR via Ollama")
    parser.add_argument("input_pdf", help="Path to input PDF")
    parser.add_argument("output_md", help="Path to output Markdown file")
    parser.add_argument("--model", default="qwen4:latest", help="Ollama vision model name")
    parser.add_argument("--dpi", type=int, default=150, help="DPI for pdftoppm rendering")
    parser.add_argument("--start", type=int, default=1, help="First page (1-based)")
    parser.add_argument("--end", type=int, default=0, help="Last page (0 = all)")
    parser.add_argument("--concurrency", type=int, default=2, help="Parallel OCR requests")
    parser.add_argument("--timeout", type=int, default=600, help="Per-request timeout in seconds")
    parser.add_argument("--tmpdir", default=None, help="Temporary directory for PNGs")
    
    args = parser.parse_args()
    
    pdf_path = Path(args.input_pdf).resolve()
    if not pdf_path.exists():
        print(f"ERROR: PDF not found: {pdf_path}", file=sys.stderr)
        sys.exit(1)
    
    output_path = Path(args.output_md).resolve()
    output_path.parent.mkdir(parents=True, exist_ok=True)
    
    # Determine page count
    try:
        result = subprocess.run(
            ["pdftoppm", "-f", "1", "-l", "1", str(pdf_path), os.devnull],
            capture_output=True, text=True, timeout=10
        )
        # Get page count via Python
        import subprocess
        r = subprocess.run(
            [sys.executable, "-c", f"import fitz; doc=fitz.open(r'{pdf_path}'); print(doc.page_count)"],
            capture_output=True, text=True, timeout=10
        )
        if r.returncode == 0:
            total_pages = int(r.stdout.strip())
        else:
            # Fallback: try pdfinfo
            r2 = subprocess.run(["pdfinfo", str(pdf_path)], capture_output=True, text=True, timeout=10)
            total_pages = 0
            for line in r2.stdout.splitlines():
                if line.startswith("Pages:"):
                    total_pages = int(line.split(":")[1].strip())
                    break
    except Exception:
        total_pages = 0
    
    end_page = args.end if args.end > 0 else (total_pages if total_pages > 0 else 999999)
    end_page = min(end_page, total_pages) if total_pages > 0 else end_page
    
    print(f"PDF: {pdf_path}")
    print(f"Pages: {args.start}-{end_page}")
    print(f"Model: {args.model}")
    print(f"DPI: {args.dpi}")
    print(f"Concurrency: {args.concurrency}")
    print(f"Output: {output_path}")
    print()
    
    # Temporary directory for PNGs
    tmpdir = args.tmpdir or os.path.join(os.environ.get("TEMP", "/tmp"), "pdf_ocr_pngs")
    os.makedirs(tmpdir, exist_ok=True)
    
    # Render pages
    png_files = run_pdftoppm(str(pdf_path), tmpdir, args.dpi, args.start, end_page)
    
    if not png_files:
        print("ERROR: No PNG files generated. Check pdftoppm installation.", file=sys.stderr)
        sys.exit(1)
    
    # Map page numbers to PNG files
    page_to_png: dict[int, str] = {}
    for png_path in png_files:
        # pdftoppm names: page-001.png, page-002.png, etc.
        stem = Path(png_path).stem  # page-001
        try:
            page_num = int(stem.split("-")[-1])
            page_to_png[page_num] = png_path
        except ValueError:
            pass
    
    if not page_to_png:
        print("ERROR: Could not map PNG files to page numbers.", file=sys.stderr)
        sys.exit(1)
    
    sorted_pages = sorted(page_to_png.keys())
    print(f"\nOCR starting on {len(sorted_pages)} pages...\n")
    
    # OCR pages with concurrency
    results: dict[int, OcrResult] = {}
    instruction = (
        "You are an OCR engine. Transcribe the entire visible content of this "
        "document page as Markdown.\n\n"
        "Rules:\n"
        "1. Output only the transcribed content: no preamble, explanations, or comments.\n"
        "2. Preserve the reading order: top to bottom, left to right; in multi-column "
        "layouts, finish one column before the next.\n"
        "3. Keep the original language and exact wording. Do not translate, summarise, "
        "or paraphrase.\n"
        "4. Reproduce headings with Markdown levels (#, ##, ###) matching their visual "
        "hierarchy.\n"
        "5. Render tables as Markdown tables with a header row and a \"| --- |\" separator, "
        "keeping every column and every row.\n"
        "6. Render mathematical formulas as LaTeX: inline $...$, display $$...$$.\n"
        "7. Preserve lists (bullets and numbering) and code blocks.\n"
        "8. Transcribe text exactly as printed; if a word is illegible, give your best "
        "reading without inventing content."
    )
    
    def process_page(page_num: int) -> OcrResult:
        png_path = page_to_png[page_num]
        result = ocr_single_page(page_num, png_path, args.model, instruction)
        status = "OK" if result.error is None else f"ERR: {result.error}"
        print(f"  Page {page_num:4d}: {status} ({result.elapsed:.1f}s, {len(result.markdown)} chars)", flush=True)
        return result
    
    start_time = time.time()
    
    with ThreadPoolExecutor(max_workers=args.concurrency) as executor:
        futures = {executor.submit(process_page, p): p for p in sorted_pages}
        for future in as_completed(futures):
            result = future.result()
            results[result.page] = result
    
    total_elapsed = time.time() - start_time
    
    # Assemble Markdown
    print(f"\nAssembling Markdown...")
    
    lines = []
    lines.append(f"# {pdf_path.name}")
    lines.append("")
    lines.append(f"**Pages:** {args.start}-{end_page} of {total_pages}")
    lines.append(f"**Model:** {args.model}")
    lines.append(f"**Generated:** {time.strftime('%Y-%m-%d %H:%M:%S')}")
    lines.append(f"**Total time:** {total_elapsed:.1f}s ({total_elapsed/max(len(sorted_pages),1):.1f}s/page)")
    lines.append("")
    lines.append("---")
    lines.append("")
    
    for page_num in sorted_pages:
        result = results.get(page_num)
        lines.append(f"## Page {page_num}")
        lines.append("")
        if result and result.error is None:
            lines.append(result.markdown)
        elif result:
            lines.append(f"*[OCR error: {result.error}]*")
        else:
            lines.append("*[Page not processed]*")
        lines.append("")
        lines.append("---")
        lines.append("")
    
    output_path.write_text("\n".join(lines), encoding="utf-8")
    
    # Cleanup PNGs
    print(f"\nCleaning up temporary PNGs...")
    for png_path in png_files:
        try:
            os.remove(png_path)
        except OSError:
            pass
    try:
        os.rmdir(tmpdir)
    except OSError:
        pass
    
    print(f"\nDone! Output: {output_path}")
    print(f"File size: {output_path.stat().st_size / 1024:.1f} KB")


if __name__ == "__main__":
    main()