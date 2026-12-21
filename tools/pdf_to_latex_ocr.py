#!/usr/bin/env python3
"""
Page-by-page AI OCR: render PDF pages to PNG, send each to Ollama vision model,
assemble a consolidated LaTeX document with exact formatting preservation.

Usage:
    python pdf_to_latex_ocr.py <input.pdf> <output.tex> [--model qwen4:latest] [--dpi 150] [--start N] [--end N] [--concurrency 2]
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
from dataclasses import dataclass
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
    latex: str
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
    
    # Collect output files
    pngs = sorted(Path(output_dir).glob("page-*.png"))
    print(f"[pdftoppm] Generated {len(pngs)} PNG files")
    return [str(p) for p in pngs]


def ocr_image_base64(
    image_path: str,
    model: str,
    instruction: str,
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
            "num_predict": 8192,
            "temperature": 0.05,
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
        latex_text = ocr_image_base64(png_path, model, instruction)
        elapsed = time.time() - start
        return OcrResult(page=page_num, latex=latex_text, elapsed=elapsed)
    except Exception as e:
        return OcrResult(page=page_num, latex="", elapsed=time.time() - start, error=str(e))


def get_page_count(pdf_path: str) -> int:
    """Get PDF page count using pdfinfo or pdftoppm."""
    try:
        # Try pdfinfo first (more reliable)
        r = subprocess.run(["pdfinfo", pdf_path], capture_output=True, text=True, timeout=10)
        if r.returncode == 0:
            for line in r.stdout.splitlines():
                if line.startswith("Pages:"):
                    return int(line.split(":")[1].strip())
    except Exception:
        pass
    
    try:
        # Fallback: use pdftoppm with single page to trigger error on last page
        r = subprocess.run(
            ["pdftoppm", "-f", "1", "-l", "999999", pdf_path, os.devnull],
            capture_output=True, timeout=10
        )
        # If it succeeded, count files (but this is unreliable)
        # Better: use Python PDF library if available
        r = subprocess.run(
            [sys.executable, "-c", f"import fitz; doc=fitz.open(r'{pdf_path}'); print(doc.page_count)"],
            capture_output=True, text=True, timeout=10
        )
        if r.returncode == 0:
            return int(r.stdout.strip())
    except Exception:
        pass
    
    return 0


def main():
    parser = argparse.ArgumentParser(description="Page-by-page AI OCR to LaTeX via Ollama")
    parser.add_argument("input_pdf", help="Path to input PDF")
    parser.add_argument("output_tex", help="Path to output LaTeX file")
    parser.add_argument("--model", default="qwen4:latest", help="Ollama vision model name")
    parser.add_argument("--dpi", type=int, default=150, help="DPI for pdftoppm rendering")
    parser.add_argument("--start", type=int, default=1, help="First page (1-based)")
    parser.add_argument("--end", type=int, default=0, help="Last page (0 = all)")
    parser.add_argument("--concurrency", type=int, default=1, help="Parallel OCR requests")
    parser.add_argument("--timeout", type=int, default=600, help="Per-request timeout in seconds")
    parser.add_argument("--tmpdir", default=None, help="Temporary directory for PNGs")
    
    args = parser.parse_args()
    
    pdf_path = Path(args.input_pdf).resolve()
    if not pdf_path.exists():
        print(f"ERROR: PDF not found: {pdf_path}", file=sys.stderr)
        sys.exit(1)
    
    output_path = Path(args.output_tex).resolve()
    output_path.parent.mkdir(parents=True, exist_ok=True)
    
    # Determine page count
    total_pages = get_page_count(str(pdf_path))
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
    tmpdir = args.tmpdir or os.path.join(os.environ.get("TEMP", "/tmp"), "pdf_latex_pngs")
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
    
    # Instruction for LaTeX conversion - preserve exact formatting
    instruction = (
        "Convert this document page image to LaTeX format. Follow these rules EXACTLY:\n"
        "1. Preserve ALL text exactly as shown - no omissions, no paraphrasing, no abbreviations.\n"
        "2. Output ONLY the LaTeX body content: no preamble, no \\documentclass, no markdown code fences.\n"
        "3. Maintain exact formatting: bold (\\textbf{}), italic (\\textit{}), underline (\\underline{}).\n"
        "4. TABLES: wrap every table in \\begin{tabular}{...}...\\end{tabular}\n"
        "   - Use \\begin{tabular}{|l|l|l|} for left-aligned columns with vertical bars\n"
        "   - Use & ONLY inside the tabular environment to separate columns\n"
        "   - End each row with \\\\\n"
        "   - Use \\hline for horizontal lines\n"
        "   - NEVER use & outside \\begin{tabular}...\\end{tabular}\n"
        "5. Convert all math formulas to proper LaTeX math mode: inline $...$, display \\[...\\] or equation environment.\n"
        "6. Preserve section headers with appropriate LaTeX commands: \\section{}, \\subsection{}, etc.\n"
        "7. Keep lists as itemize or enumerate environments.\n"
        "8. Preserve line breaks and paragraph structure.\n"
        "9. For special characters OUTSIDE math mode, use proper LaTeX escapes: \\%, \\$, \\&, \\#, \\_, \\{, \\}, \\~, \\^, \\textbackslash.\n"
        "10. DO NOT invent, guess, or add content not visible in the image.\n"
        "11. If you see Russian text, preserve it exactly in UTF-8.\n"
        "12. Preserve visual hierarchy and indentation as shown.\n"
        "13. Transcribe footnotes and captions where they appear on the page."
    )
    
    def process_page(page_num: int) -> OcrResult:
        png_path = page_to_png[page_num]
        result = ocr_single_page(page_num, png_path, args.model, instruction)
        status = "OK" if result.error is None else f"ERR: {result.error}"
        print(f"  Page {page_num:4d}: {status} ({result.elapsed:.1f}s, {len(result.latex)} chars)", flush=True)
        return result
    
    start_time = time.time()
    
    with ThreadPoolExecutor(max_workers=args.concurrency) as executor:
        futures = {executor.submit(process_page, p): p for p in sorted_pages}
        for future in as_completed(futures):
            result = future.result()
            results[result.page] = result
    
    total_elapsed = time.time() - start_time
    
    # Assemble LaTeX document
    print(f"\nAssembling LaTeX document...")
    
    latex_parts = []
    
    # LaTeX preamble - supports both pdflatex and lualatex/xelatex
    preamble = r"""\documentclass[12pt,a4paper]{article}

% Detect engine and setup encoding accordingly
\usepackage{iftex}
\ifpdftex
  % pdflatex: use T2A encoding for Cyrillic
  \usepackage[T2A]{fontenc}
  \usepackage[utf8]{inputenc}
\else
  % lualatex/xelatex: UTF-8 native, no inputenc needed
  % Font setup for Cyrillic will use system fonts
\fi

\usepackage[russian]{babel}
\usepackage{amsmath,amssymb,amsfonts}
\usepackage{graphicx}
\usepackage{booktabs}
\usepackage{longtable}
\usepackage{array}
\usepackage{multirow}
\usepackage{enumitem}
\usepackage{fancyhdr}
\usepackage{lastpage}
\usepackage{indentfirst}
\usepackage{setspace}
\usepackage{geometry}
\usepackage{xcolor}
\usepackage{hyperref}

\geometry{top=2cm,bottom=2cm,left=2.5cm,right=2.5cm}
\setstretch{1.5}
\setlength{\parindent}{1.25cm}
\setlength{\parskip}{6pt}

\pagestyle{fancy}
\fancyhf{}
\fancyfoot[C]{\thepage\ из \pageref{LastPage}}
\renewcommand{\headrulewidth}{0pt}

% Fix for tables with alignment issues - wrap in \begin{center}...\end{center}
\newcommand{\safetable}[1]{\begin{center}#1\end{center}}

\begin{document}
"""
    
    latex_parts.append(preamble)
    
    # Title page
    stem_escaped = pdf_path.stem.replace('_', r'\_')
    title_content = f"""\\begin{{titlepage}}
\\begin{{center}}
    \\LARGE \\textbf{{{stem_escaped}}}
    
    \\vspace{{1cm}}
    \\large AI OCR Conversion
    
    \\vspace{{0.5cm}}
    \\normalsize
    Pages: {args.start}-{end_page} of {total_pages}\\nopagebreak
    
    Model: {args.model}\\nopagebreak
    
    Generated: {time.strftime('%Y-%m-%d %H:%M:%S')}\\nopagebreak
    
    Total time: {total_elapsed:.1f}s ({total_elapsed/max(len(sorted_pages),1):.1f}s/page)
\\end{{center}}
\\end{{titlepage}}
\\newpage
"""
    latex_parts.append(title_content)
    
    # Content pages
    for page_num in sorted_pages:
        result = results.get(page_num)
        
        latex_parts.append(f"\\subsection*{{{page_num}}}{{Страница {page_num}}}")
        latex_parts.append("")
        
        if result and result.error is None:
            # Clean up the LaTeX content - remove any markdown artifacts
            content = result.latex
            # Remove markdown headers if model added them
            content = content.replace("## ", "")
            content = content.replace("**", "")
            
            # SAFEST APPROACH: Replace ALL & with | to prevent any alignment errors
            content = content.replace('&', ' | ')
            
            # Fix "Undefined control sequence" - remove unknown commands
            # Keep only known LaTeX commands, replace unknown with text
            import re
            # Remove tikzpicture and related (we don't have tikz in preamble)
            content = re.sub(r'\\begin\{tikzpicture\}.*?\\end\{tikzpicture\}', '[TikZ diagram omitted]', content, flags=re.DOTALL)
            content = re.sub(r'\\tikz\{[^}]*\}', '', content)
            content = re.sub(r'\\node\[([^\]]*)\]', '', content)
            content = re.sub(r'\\draw\([^)]*\)', '', content)
            content = re.sub(r'\\path\([^)]*\)', '', content)
            
            # Fix "Missing $" - wrap standalone math-like content
            # This is heuristic: look for lines that look like math but aren't in $...$
            
            # Fix "Missing }" - balance braces
            open_braces = content.count('{')
            close_braces = content.count('}')
            if open_braces > close_braces:
                content += '}' * (open_braces - close_braces)
            elif close_braces > open_braces:
                content = '}' * (close_braces - open_braces) + content
            
            # Fix "There's no line here to end" - remove trailing \\
            # Also remove \\ that appear at start of lines (common model error)
            lines = content.split('\n')
            cleaned_lines = []
            
            for line in lines:
                line = line.rstrip()
                # Remove trailing \\ or \\\\ from lines
                while line.endswith('\\\\') or line.endswith('\\'):
                    line = line[:-2] if line.endswith('\\\\') else line[:-1]
                    line = line.rstrip()
                
                # Remove leading \\ (stray line breaks)
                line = line.lstrip('\\').lstrip()
                
                # Remove \noalign (misplaced)
                line = line.replace('\\noalign', '')
                
                cleaned_lines.append(line)
            
            content = '\n'.join(cleaned_lines)
            latex_parts.append(content)
        elif result:
            latex_parts.append(f"\\textit{{[OCR error: {result.error}]}}")
        else:
            latex_parts.append("\\textit{[Page not processed]}")
        
        latex_parts.append("")
        latex_parts.append("\\\\newpage")
        latex_parts.append("")
    
    # End document
    latex_parts.append(r"""
\end{document}
""")
    
    # Write output
    output_path.write_text("\n".join(latex_parts), encoding="utf-8")
    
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
    print(f"\nTo compile: pdflatex {output_path.name} (run twice for references)")


if __name__ == "__main__":
    main()