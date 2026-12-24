#!/usr/bin/env python3
"""Combine all detailed domain PDFs into one comprehensive document."""

from pypdf import PdfReader, PdfWriter
import os
from pathlib import Path

INPUT_DIR = r"D:\Projects\AI\MCPserver01\input"
OUTPUT_DIR = r"D:\Projects\AI\MCPserver01\input"

def combine_pdfs(pdf_files, output_pdf):
    """Combine multiple PDF files into one."""
    writer = PdfWriter()
    
    for pdf_file in pdf_files:
        if os.path.exists(pdf_file):
            reader = PdfReader(pdf_file)
            for page in reader.pages:
                writer.add_page(page)
            print(f"Added: {os.path.basename(pdf_file)} ({len(reader.pages)} pages)")
        else:
            print(f"WARNING: File not found: {pdf_file}")
    
    with open(output_pdf, 'wb') as f:
        writer.write(f)
    
    print(f"\nCreated: {output_pdf}")
    print(f"Total pages: {len(writer.pages)}")
    print(f"Size: {os.path.getsize(output_pdf) / 1024:.1f} KB")

def main():
    input_path = Path(INPUT_DIR)
    
    # Find all detailed PDFs
    detailed_pdfs = sorted(input_path.glob("*_detailed.pdf"))
    
    if not detailed_pdfs:
        print("ERROR: No *_detailed.pdf files found!")
        return
    
    print(f"Found {len(detailed_pdfs)} detailed PDF files:")
    for pdf in detailed_pdfs:
        size_kb = pdf.stat().st_size / 1024
        print(f"  - {pdf.name} ({size_kb:.1f} KB)")
    
    # Combine into one master document
    combine_pdfs(detailed_pdfs, os.path.join(OUTPUT_DIR, "all_domains_detailed.pdf"))
    
    print(f"\n✓ Master document created: all_domains_detailed.pdf")
    print(f"✓ Ready for OCR testing!")

if __name__ == "__main__":
    main()