# Шрифт Segoe UI - поддержка Unicode суб/суперскриптов

## ✅ Решение найдено!

**Используемый шрифт:** `segoeui.ttf` (Segoe UI) - стандартный шрифт Windows 10/11

### Почему Segoe UI работает:
- ✅ Отлично поддерживает Unicode subscript (₀₁₂₃₄₅₆₇₈₉)
- ✅ Отлично поддерживает Unicode superscript (⁰¹²³⁴⁵⁶⁷⁸⁹)  
- ✅ Поддерживает кириллицу
- ✅ Встроен в Windows (не требует установки)
- ✅ Используется вgenerate_test_images.py по умолчанию

### Тестовые изображения:
1. **font_test_comparison.png** - сравнение разных шрифтов
2. **test_math_formulas.png** - математические формулы с ₂ ³ ⁿ
3. **test_chemistry.png** - химические формулы H₂O CO₂ H₂SO₄
4. **test_organic_structures.png** - органика CₙH₂ₙ₊₂

### Unicode символы которые теперь работают:

#### Нижние индексы (subscripts):
```
₀ ₁ ₂ ₃ ₄ ₅ ₆ ₇ ₈ ₉
```

#### Верхние индексы (superscripts):
```
⁰ ¹ ² ³ ⁴ ⁵ ⁶ ⁷ ⁸ ⁹
⁺ ⁻ ⁼ ⁽ ⁾
```

#### Примеры в сгенерированных файлах:

**Математика:**
- `E = mc²` (верхний индекс)
- `x₁, x₂, ..., xₙ` (нижние индексы)  
- `∫₀^∞ e^(-x²) dx` (комбинация)
- `log₂(8) = 3` (основание логарифма)

**Химия:**
- `H₂O` (вода)
- `CO₂` (углекислый газ)
- `H₂SO₄` (серная кислота)
- `C₆H₁₂O₆` (глюкоза)

**Органика:**
- `CₙH₂ₙ₊₂` (алканы)
- `CH₃-CH₂-CH₃` (пропан)
- `C₆H₆` (бензол)

## 🎯 Результат:

Все тестовые PDF файлы теперь содержат **корректно отображаемые** Unicode нижние и верхние индексы благодаря шрифту Segoe UI!

### Файлы для тестирования OCR:
```
input/
├── test_math.pdf              # Математика с ₁ ₂ ³ ⁿ
├── test_chemistry.pdf         # Химия с H₂O CO₂
├── test_organic_structures.pdf # Органика CₙH₂ₙ
├── font_test_comparison.png   # Визуальное сравнение шрифтов
└── all_tests_combined.pdf     # Все типы контента
```

## 🚀 Готово к использованию!

Теперь можно тестировать OCR на文件中 с правильными Unicode символами:

```powershell
# Тест математики
python tools/pdf_ai_ocr.py "input\test_math.pdf" "output\math_unicode.md" --model qwen4:latest

# Тест химии  
python tools/pdf_ai_ocr.py "input\test_chemistry.pdf" "output\chem_unicode.md" --model qwen4:latest

# Тест органики
python tools/pdf_ai_ocr.py "input\test_organic_structures.pdf" "output\org_unicode.md" --model qwen4:latest
```

Модель qwen4 должна теперь корректно распознавать как обычные символы, так и Unicode индексы!