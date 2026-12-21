#!/usr/bin/env python3
"""Post-process LaTeX file to fix common errors from AI OCR output."""

import re
import sys
from pathlib import Path

def fix_latex_content(content: str) -> str:
    """Apply all fixes to LaTeX content."""
    
    # Split into preamble, body, and postamble
    begin_doc = content.find('\\begin{document}')
    end_doc = content.find('\\end{document}')
    
    if begin_doc == -1 or end_doc == -1:
        print("WARNING: Could not find \\begin{document} or \\end{document}")
        return content
    
    preamble = content[:begin_doc + len('\\begin{document}')]
    body = content[begin_doc + len('\\begin{document}'):end_doc]
    postamble = content[end_doc:]
    
    # Apply fixes ONLY to body content
    body = fix_body_content(body)
    
    return preamble + body + postamble

def fix_body_content(body: str) -> str:
    """Apply fixes to document body content only."""
    
    # 1. Replace ALL & with | (prevents alignment tab errors)
    body = body.replace('&', ' | ')
    
    # 2. Remove tikzpicture environments (not in preamble)
    body = re.sub(r'\\begin\{tikzpicture\}.*?\\end\{tikzpicture\}', '[TikZ diagram omitted]', body, flags=re.DOTALL)
    body = re.sub(r'\\tikz\{[^}]*\}', '', body)
    body = re.sub(r'\\node\[([^\]]*)\]', '', body)
    body = re.sub(r'\\draw\([^)]*\)', '', body)
    body = re.sub(r'\\path\([^)]*\)', '', body)
    
    # 3. Balance braces
    open_braces = body.count('{')
    close_braces = body.count('}')
    if open_braces > close_braces:
        body += '}' * (open_braces - close_braces)
    elif close_braces > open_braces:
        body = '}' * (close_braces - open_braces) + body
    
    # 4. Clean up lines
    lines = body.split('\n')
    cleaned_lines = []
    
    for line in lines:
        line = line.rstrip()
        
        # Remove trailing \\ or \\\\ 
        while line.endswith('\\\\') or line.endswith('\\'):
            line = line[:-2] if line.endswith('\\\\') else line[:-1]
            line = line.rstrip()
        
        # Remove leading \\ 
        line = line.lstrip('\\').lstrip()
        
        # Remove \noalign
        line = line.replace('\\noalign', '')
        
        cleaned_lines.append(line)
    
    body = '\n'.join(cleaned_lines)
    
    # 5. Fix Unicode subscript/superscript characters
    unicode_math = {
        '\u2081': '1', '\u2082': '2', '\u2083': '3', '\u2084': '4',
        '\u2085': '5', '\u2086': '6', '\u2087': '7', '\u2088': '8',
        '\u2089': '9', '\u2080': '0',
        '\u00b2': '2', '\u00b3': '3',
    }
    for uni, latex in unicode_math.items():
        body = body.replace(uni, latex)
    
    return body

def main():
    if len(sys.argv) < 2:
        print("Usage: python fix_latex.py <input.tex> [output.tex]")
        sys.exit(1)
    
    input_path = Path(sys.argv[1])
    output_path = Path(sys.argv[2]) if len(sys.argv) > 2 else input_path.with_suffix('.fixed.tex')
    
    if not input_path.exists():
        print(f"ERROR: File not found: {input_path}")
        sys.exit(1)
    
    print(f"Reading: {input_path}")
    content = input_path.read_text(encoding='utf-8')
    print(f"Original size: {len(content)} chars")
    
    print("Applying fixes...")
    fixed_content = fix_latex_content(content)
    print(f"Fixed size: {len(fixed_content)} chars")
    
    output_path.write_text(fixed_content, encoding='utf-8')
    print(f"Written: {output_path}")
    print(f"Size: {output_path.stat().st_size / 1024:.1f} KB")

if __name__ == "__main__":
    main()