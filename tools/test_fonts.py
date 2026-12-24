#!/usr/bin/env python3
"""Test font rendering of Unicode subscripts and superscripts."""

from PIL import Image, ImageDraw, ImageFont
import os

OUTPUT_DIR = r"D:\Projects\AI\MCPserver01\input"

# Test strings with various Unicode sub/superscript characters
test_text = [
    "H₂O  CO₂  H₂SO₄",  # Chemical formulas
    "x₁ x₂ xₙ  а₁ а₂ аₙ",  # Subscripts (Latin + Cyrillic)
    "x² x³ xⁿ  a² a³ aⁿ",  # Superscripts
    "E = mc²  ∫₀^∞  log₂(8)",  # Mixed
    "₁₂₃₄₅₆₇₈₉₀  ⁰¹²³⁴⁵⁶⁷⁸⁹",  # All digits
    "₀₁₂₃₄₅₆₇₈₉  ⁰¹²³⁴⁵⁶⁷⁸⁹",  # With more chars
]

fonts_to_test = [
    ("segoeui.ttf", "Segoe UI"),
    ("arial.ttf", "Arial"),
    ("tahoma.ttf", "Tahoma"),
    ("calibri.ttf", "Calibri"),
    ("cambria.ttc", "Cambria"),
]

img = Image.new('RGB', (900, 800), color='white')
draw = ImageDraw.Draw(img)

y = 30
draw.text((50, y), "Font comparison for Unicode sub/superscripts", fill='black', font=ImageFont.load_default())
y += 50

for font_name, font_display_name in fonts_to_test:
    try:
        font = ImageFont.truetype(font_name, 24)
        draw.text((50, y), f"{font_display_name}:", fill='blue', font=ImageFont.load_default())
        y += 30
        
        for i, text in enumerate(test_text[:3]):  # First 3 test strings
            draw.text((70, y), text, fill='black', font=font)
            y += 35
        
        y += 20
        
    except Exception as e:
        draw.text((50, y), f"{font_display_name}: ERROR - {str(e)[:50]}", fill='red', font=ImageFont.load_default())
        y += 40

img.save(os.path.join(OUTPUT_DIR, "font_test_comparison.png"))
print(f"Font comparison saved to: {OUTPUT_DIR}\\font_test_comparison.png")
print("\nOpen the image to see which fonts render Unicode sub/superscripts correctly.")