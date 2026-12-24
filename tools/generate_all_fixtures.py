#!/usr/bin/env python3
"""Generate all test fixtures for PdfInsight OCR testing."""

import subprocess
import sys
from pathlib import Path

def run_script(script_name: str, description: str) -> bool:
    """Run a Python script and report success/failure."""
    script_path = Path(__file__).parent / script_name
    
    if not script_path.exists():
        print(f"[X] {script_name} not found")
        return False
    
    print(f"\n{'='*60}")
    print(f"Running {script_name}: {description}")
    print(f"{'='*60}")
    
    try:
        result = subprocess.run(
            [sys.executable, str(script_path)],
            capture_output=True,
            text=True,
            timeout=300
        )
        
        if result.returncode == 0:
            print(f"[OK] {script_name} completed successfully")
            if result.stdout:
                print(result.stdout)
            return True
        else:
            print(f"[FAIL] {script_name} failed with code {result.returncode}")
            if result.stderr:
                print(f"Error: {result.stderr}")
            return False
            
    except subprocess.TimeoutExpired:
        print(f"[TIMEOUT] {script_name} timed out")
        return False
    except Exception as e:
        print(f"[ERROR] {script_name} failed: {e}")
        return False

def main():
    """Generate all test fixtures."""
    print("PdfInsight Test Fixture Generator")
    print("="*60)
    
    scripts = [
        ("generate_test_images.py", "Generate test PNG images"),
        ("generate_detailed_domains.py", "Generate 9 domain-specific PDFs"),
    ]
    
    results = []
    for script, description in scripts:
        results.append(run_script(script, description))
    
    print("\n" + "="*60)
    print("SUMMARY")
    print("="*60)
    
    successful = sum(results)
    total = len(results)
    
    print(f"Successfully generated: {successful}/{total}")
    
    if successful == total:
        print("\n[OK] All fixtures generated successfully!")
        print("\nGenerated files in input/:")
        
        input_dir = Path(__file__).parent.parent / "input"
        if input_dir.exists():
            pdf_files = list(input_dir.glob("*.pdf"))
            png_files = list(input_dir.glob("*.png"))
            print(f"  PDF files: {len(pdf_files)}")
            print(f"  PNG files: {len(png_files)}")
            
            total_size = sum(f.stat().st_size for f in pdf_files + png_files)
            print(f"  Total size: {total_size / 1024 / 1024:.2f} MB")
        
        return 0
    else:
        print(f"\n[FAIL] {total - successful} script(s) failed")
        return 1

if __name__ == "__main__":
    sys.exit(main())