#!/usr/bin/env python3
"""Combine PNG images into PDF files for OCR testing."""

from PIL import Image
import os
from pathlib import Path

INPUT_DIR = r"D:\Projects\AI\MCPserver01\input"
OUTPUT_DIR = r"D:\Projects\AI\MCPserver01\input"

def combine_pngs_to_pdf(png_files, output_pdf, title="Test Document"):
    """Combine multiple PNG files into a single PDF."""
    images = []
    
    for png_file in png_files:
        img = Image.open(png_file).convert('RGB')
        images.append(img)
    
    if not images:
        print(f"ERROR: No images found for {output_pdf}")
        return
    
    # Save first image as PDF, append rest
    first_img = images[0]
    if len(images) > 1:
        first_img.save(output_pdf, save_all=True, append_images=images[1:])
    else:
        first_img.save(output_pdf)
    
    print(f"Created: {output_pdf} ({len(images)} pages)")

def main():
    input_path = Path(INPUT_DIR)
    png_files = sorted(input_path.glob("test_*.png"))
    
    if not png_files:
        print(f"ERROR: No test_*.png files found in {INPUT_DIR}")
        return
    
    print(f"Found {len(png_files)} PNG files:")
    for f in png_files:
        print(f"  - {f.name}")
    
    # 1. All images in one PDF
    combine_pngs_to_pdf(png_files, os.path.join(OUTPUT_DIR, "all_tests_combined.pdf"), "All Test Types")
    
    # 2. Individual category PDFs
    categories = {
        "tables": ["test_table.png"],
        "text_formatting": ["test_formatted_text.png"],
        "math": ["test_math_formulas.png"],
        "diagrams": ["test_diagram.png"],
        "multicolumn": ["test_multicolumn.png"],
        "chemistry": ["test_chemistry.png"],
        "organic_structures": ["test_organic_structures.png"],
        "biology": ["test_biology.png"],
        "life_activities": ["test_life_activities.png"],
        "mixed": ["test_mixed.png"],
    }
    
    for category, files in categories.items():
        file_paths = [os.path.join(INPUT_DIR, f) for f in files if os.path.exists(os.path.join(INPUT_DIR, f))]
        if file_paths:
            combine_pngs_to_pdf(file_paths, os.path.join(OUTPUT_DIR, f"test_{category}.pdf"), f"Test: {category}")
    
    # 3. Complex mixed document (tables + math + text + chemistry + organics + biology)
    complex_files = [
        os.path.join(INPUT_DIR, "test_table.png"),
        os.path.join(INPUT_DIR, "test_math_formulas.png"),
        os.path.join(INPUT_DIR, "test_formatted_text.png"),
        os.path.join(INPUT_DIR, "test_chemistry.png"),
        os.path.join(INPUT_DIR, "test_organic_structures.png"),
        os.path.join(INPUT_DIR, "test_biology.png"),
    ]
    complex_files = [f for f in complex_files if os.path.exists(f)]
    if complex_files:
        combine_pngs_to_pdf(complex_files, os.path.join(OUTPUT_DIR, "test_complex_mixed.pdf"), "Complex Mixed Content")
    
    print(f"\nAll PDF files created in: {OUTPUT_DIR}")
    
    # List all PDFs
    pdf_files = list(Path(OUTPUT_DIR).glob("*.pdf"))
    print(f"\nTotal PDF files: {len(pdf_files)}")
    for pdf in sorted(pdf_files):
        size_kb = pdf.stat().st_size / 1024
        print(f"  - {pdf.name} ({size_kb:.1f} KB)")

if __name__ == "__main__":
    main()