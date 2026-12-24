#!/usr/bin/env python3
"""Generate test PNG images with different content types for OCR testing."""

from PIL import Image, ImageDraw, ImageFont
import os
import math

OUTPUT_DIR = r"D:\Projects\AI\MCPserver01\input"
os.makedirs(OUTPUT_DIR, exist_ok=True)

# Try to use a font that supports Cyrillic and Unicode sub/superscripts
# Segoe UI Symbol has good Unicode coverage including subscripts/superscripts
try:
    # Try multiple fonts in order of preference
    font_paths = [
        ("segoeui.ttf", 36),      # Segoe UI - Windows default, good Unicode support
        ("segoeuisl.ttf", 36),    # Segoe UI Semilight
        ("arial.ttf", 36),         # Arial fallback
        ("tahoma.ttf", 36),        # Tahoma fallback
    ]
    
    font_large = None
    font_medium = None
    font_small = None
    
    for font_name, size in font_paths:
        try:
            font_large = ImageFont.truetype(font_name, size)
            font_medium = ImageFont.truetype(font_name, int(size * 0.7))
            font_small = ImageFont.truetype(font_name, int(size * 0.55))
            print(f"Using font: {font_name}")
            break
        except:
            continue
    
    if font_large is None:
        # Final fallback to default
        font_large = ImageFont.load_default()
        font_medium = ImageFont.load_default()
        font_small = ImageFont.load_default()
        print("Using default font (limited Unicode support)")
        
except Exception as e:
    print(f"Font loading error: {e}")
    font_large = ImageFont.load_default()
    font_medium = ImageFont.load_default()
    font_small = ImageFont.load_default()

def create_table_image():
    """Image with a data table."""
    img = Image.new('RGB', (800, 600), color='white')
    draw = ImageDraw.Draw(img)
    
    # Title
    draw.text((50, 30), "Таблица результатов измерений", fill='black', font=font_large)
    
    # Table data
    headers = ["№", "Измерение", "Значение", "Ед. изм.", "Погрешность"]
    rows = [
        ["1", "Длина", "125.4", "см", "±0.1"],
        ["2", "Масса", "350.2", "г", "±0.5"],
        ["3", "Время", "45.7", "с", "±0.2"],
        ["4", "Температура", "22.3", "°C", "±0.1"],
        ["5", "Давление", "101.3", "кПа", "±0.01"],
    ]
    
    y_start = 100
    row_height = 40
    col_widths = [50, 200, 150, 100, 150]
    
    # Draw headers
    x = 50
    for i, header in enumerate(headers):
        draw.text((x, y_start), header, fill='black', font=font_medium)
        x += col_widths[i]
    
    # Draw horizontal line under headers
    draw.line([(50, y_start + 35), (750, y_start + 35)], fill='black', width=2)
    
    # Draw rows
    for row_idx, row in enumerate(rows):
        y = y_start + (row_idx + 1) * row_height
        x = 50
        for col_idx, cell in enumerate(row):
            draw.text((x, y), cell, fill='black', font=font_medium)
            x += col_widths[col_idx]
    
    img.save(os.path.join(OUTPUT_DIR, "test_table.png"))
    print("test_table.png created")

def create_text_with_formatting():
    """Image with various text formatting."""
    img = Image.new('RGB', (800, 600), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 50
    
    # Bold title
    draw.text((50, y), "ЖИРНЫЙ ЗАГОЛОВОК", fill='black', font=font_large)
    y += 60
    
    # Italic text (simulate with slanted)
    draw.text((50, y), "Курсивный текст для примера", fill='gray', font=font_medium)
    y += 40
    
    # Underlined text
    draw.text((50, y), "Подчёркнутый текст", fill='black', font=font_medium)
    draw.line([(50, y + 30), (350, y + 30)], fill='black', width=2)
    y += 60
    
    # Mixed formatting
    draw.text((50, y), "Обычный + ", fill='black', font=font_medium)
    draw.text((200, y), "Жирный", fill='black', font=font_large)
    draw.text((350, y), " + ", fill='black', font=font_medium)
    draw.text((400, y), "Курсив", fill='gray', font=font_medium)
    y += 60
    
    # Bullet list
    bullets = ["Первый пункт списка", "Второй пункт списка", "Третий пункт списка"]
    for bullet in bullets:
        draw.text((70, y), "• " + bullet, fill='black', font=font_medium)
        y += 35
    
    img.save(os.path.join(OUTPUT_DIR, "test_formatted_text.png"))
    print("test_formatted_text.png created")

def create_math_formulas():
    """Image with mathematical formulas including Unicode subscripts/superscripts."""
    img = Image.new('RGB', (800, 700), color='white')
    draw = ImageDraw.Draw(img)
    
    draw.text((50, 30), "Математические формулы", fill='black', font=font_large)
    
    y = 90
    
    # Basic formulas with Unicode sub/superscripts
    draw.text((50, y), "Основные формулы:", fill='black', font=font_medium)
    y += 35
    
    basic = [
        "E = mc²  (энергия)",
        "a² + b² = c²  (теорема Пифагора)",
        "x₁, x₂, ..., xₙ  (последовательность)",
        "f'(x), f''(x)  (производные)",
        "H₂O, CO₂  (химические формулы)",
    ]
    
    for formula in basic:
        draw.text((70, y), formula, fill='black', font=font_small)
        y += 28
    
    y += 15
    # Calculus with proper notation
    draw.text((50, y), "Исчисление:", fill='black', font=font_medium)
    y += 35
    
    calculus = [
        "∫ f(x) dx = F(x) + C",
        "lim (x→0) sin(x)/x = 1",
        "∑(n=1 to ∞) 1/n² = π²/6",
        "∫₀^∞ e^(-x²) dx = √π/2",
    ]
    
    for formula in calculus:
        draw.text((70, y), formula, fill='black', font=font_small)
        y += 28
    
    y += 15
    # Linear algebra and special functions
    draw.text((50, y), "Линейная алгебра и specials:", fill='black', font=font_medium)
    y += 35
    
    linalg = [
        "det(A) = ∑ sgn(σ) ∏ aᵢσ₍ᵢ₎",
        "∇²φ = ρ/ε₀",
        "e^(iπ) + 1 = 0  (формула Эйлера)",
        "log₂(8) = 3",
        "x₁ⁿ + x₂ⁿ = ?  (степени с индексами)",
    ]
    
    for formula in linalg:
        draw.text((70, y), formula, fill='black', font=font_small)
        y += 28
    
    img.save(os.path.join(OUTPUT_DIR, "test_math_formulas.png"))
    print("test_math_formulas.png created")

def create_diagram():
    """Image with a simple diagram/flowchart."""
    img = Image.new('RGB', (800, 600), color='white')
    draw = ImageDraw.Draw(img)
    
    draw.text((50, 30), "Блок-схема алгоритма", fill='black', font=font_large)
    
    # Boxes
    boxes = [
        (300, 120, 200, 60, "Начало"),
        (300, 220, 200, 60, "Ввод данных"),
        (300, 320, 200, 60, "Обработка"),
        (300, 420, 200, 60, "Вывод результата"),
        (300, 520, 200, 60, "Конец"),
    ]
    
    for x, y, w, h, text in boxes:
        draw.rectangle([x, y, x+w, y+h], outline='black', width=2)
        # Center text
        bbox = draw.textbbox((0, 0), text, font=font_medium)
        text_w = bbox[2] - bbox[0]
        draw.text((x + (w - text_w)//2, y + (h-24)//2), text, fill='black', font=font_medium)
    
    # Arrows between boxes
    arrow_x = 400
    for i in range(len(boxes) - 1):
        y1 = boxes[i][1] + boxes[i][3]
        y2 = boxes[i+1][1]
        draw.line([(arrow_x, y1), (arrow_x, y2)], fill='black', width=2)
        # Arrow head
        draw.polygon([(arrow_x-5, y2-10), (arrow_x+5, y2-10), (arrow_x, y2)], fill='black')
    
    img.save(os.path.join(OUTPUT_DIR, "test_diagram.png"))
    print("test_diagram.png created")

def create_multicolumn_text():
    """Image with multi-column text layout."""
    img = Image.new('RGB', (800, 600), color='white')
    draw = ImageDraw.Draw(img)
    
    draw.text((50, 30), "Двухколоночный текст", fill='black', font=font_large)
    
    # Left column
    left_text = [
        "Это левая колонка текста.",
        "Она содержит обычную",
        "информацию для примера.",
        "Текст выровнен по левому",
        "краю страницы.",
    ]
    
    # Right column
    right_text = [
        "Это правая колонка.",
        "Она также содержит текст,",
        "но отделена от левой",
        "горизонтальной линией.",
        "Обе колонки одинаковы.",
    ]
    
    y = 100
    for i in range(max(len(left_text), len(right_text))):
        if i < len(left_text):
            draw.text((50, y), left_text[i], fill='black', font=font_medium)
        if i < len(right_text):
            draw.text((450, y), right_text[i], fill='black', font=font_medium)
        y += 35
    
    # Vertical separator
    draw.line([(420, 90), (420, 300)], fill='gray', width=1)
    
    img.save(os.path.join(OUTPUT_DIR, "test_multicolumn.png"))
    print("test_multicolumn.png created")

def create_chemistry_diagram():
    """Image with chemical formulas using Unicode subscripts."""
    img = Image.new('RGB', (800, 700), color='white')
    draw = ImageDraw.Draw(img)
    
    draw.text((50, 30), "Химические формулы и реакции", fill='black', font=font_large)
    
    y = 90
    # Inorganic formulas with Unicode subscripts
    draw.text((50, y), "Неорганические соединения:", fill='black', font=font_medium)
    y += 35
    
    inorganic = [
        "H₂O (вода)",
        "CO₂ (углекислый газ)",
        "H₂SO₄ (серная кислота)",
        "NaOH (гидроксид натрия)",
        "H₃PO₄ (ортофосфорная кислота)",
        "KMnO₄ (перманганат калия)",
        "Fe₂O₃ (оксид железа)",
        "CuSO₄·5H₂O (медный купорос)",
    ]
    
    for chem in inorganic:
        draw.text((70, y), chem, fill='black', font=font_small)
        y += 28
    
    y += 20
    draw.text((50, y), "Органические соединения:", fill='black', font=font_medium)
    y += 35
    
    organic = [
        "CH₄ (метан)",
        "C₂H₆ (этан)",
        "C₃H₈ (пропан)",
        "C₆H₁₄ (гексан)",
        "C₂H₄ (этилен/этен)",
        "C₂H₂ (ацетилен/этин)",
        "C₆H₆ (бензол)",
        "C₆H₅OH (фенол)",
        "CH₃OH (метанол)",
        "C₂H₅OH (этанол)",
    ]
    
    for chem in organic[:5]:  # First 5
        draw.text((70, y), chem, fill='black', font=font_small)
        y += 28
    
    y += 20
    draw.text((50, y), "Реакции:", fill='black', font=font_medium)
    y += 35
    
    reactions = [
        "Нейтрализация: HCl + NaOH → NaCl + H₂O",
        "Горение: CH₄ + 2O₂ → CO₂ + 2H₂O",
        "Эстерификация: CH₃COOH + C₂H₅OH ⇄ CH₃COOC₂H₅ + H₂O",
        "Полимеризация: n CH₂=CH₂ → (-CH₂-CH₂-)ₙ",
    ]
    
    for reaction in reactions:
        draw.text((70, y), reaction, fill='black', font=font_small)
        y += 32
    
    img.save(os.path.join(OUTPUT_DIR, "test_chemistry.png"))
    print("test_chemistry.png created")

def create_organic_structures():
    """Image with organic chemistry structural formulas using Unicode."""
    img = Image.new('RGB', (800, 700), color='white')
    draw = ImageDraw.Draw(img)
    
    draw.text((50, 30), "Структурные формулы органических соединений", fill='black', font=font_large)
    
    y = 90
    
    # Alkanes
    draw.text((50, y), "Алканы (CₙH₂ₙ₊₂):", fill='black', font=font_medium)
    y += 30
    alkanes = [
        "Метан: CH₄",
        "Этан: CH₃-CH₃",
        "Пропан: CH₃-CH₂-CH₃",
        "Бутан: CH₃-(CH₂)₂-CH₃",
    ]
    for alkane in alkanes:
        draw.text((70, y), alkane, fill='black', font=font_small)
        y += 25
    
    y += 15
    # Alkenes
    draw.text((50, y), "Алкены (CₙH₂ₙ):", fill='black', font=font_medium)
    y += 30
    alkenes = [
        "Этен (этилен): CH₂=CH₂",
        "Пропен: CH₃-CH=CH₂",
        "Бутен-1: CH₃-CH₂-CH=CH₂",
    ]
    for alkene in alkenes:
        draw.text((70, y), alkene, fill='black', font=font_small)
        y += 25
    
    y += 15
    # Alkynes
    draw.text((50, y), "Алкины (CₙH₂ₙ₋₂):", fill='black', font=font_medium)
    y += 30
    alkynes = [
        "Этин (ацетилен): HC≡CH",
        "Пропин: CH₃-C≡CH",
    ]
    for alkyne in alkynes:
        draw.text((70, y), alkyne, fill='black', font=font_small)
        y += 25
    
    y += 15
    # Aromatics
    draw.text((50, y), "Ароматические соединения:", fill='black', font=font_medium)
    y += 30
    aromatics = [
        "Бензол: C₆H₆ (кольцо)",
        "Толуол: C₆H₅-CH₃",
        "Фенол: C₆H₅-OH",
        "Анилин: C₆H₅-NH₂",
    ]
    for aromatic in aromatics:
        draw.text((70, y), aromatic, fill='black', font=font_small)
        y += 25
    
    y += 15
    # Functional groups
    draw.text((50, y), "Функциональные группы:", fill='black', font=font_medium)
    y += 30
    groups = [
        "-OH (гидроксо/спиртовая)",
        "-COOH (карбоксильная)",
        "-NH₂ (амино)",
        "-CHO (альдегидная)",
        "-CO- (кетонная)",
        "-COO- (эфирная)",
    ]
    for group in groups:
        draw.text((70, y), group, fill='black', font=font_small)
        y += 25
    
    img.save(os.path.join(OUTPUT_DIR, "test_organic_structures.png"))
    print("test_organic_structures.png created")

def create_biology_diagram():
    """Image with biological cell structure."""
    img = Image.new('RGB', (800, 600), color='white')
    draw = ImageDraw.Draw(img)
    
    draw.text((50, 30), "Структура клетки", fill='black', font=font_large)
    
    # Cell membrane (large oval)
    draw.ellipse([200, 150, 600, 450], outline='blue', width=3)
    
    # Nucleus
    draw.ellipse([350, 250, 450, 350], outline='red', width=2)
    draw.text((370, 290), "Ядро", fill='red', font=font_small)
    
    # Mitochondria
    draw.ellipse([250, 200, 320, 250], outline='green', width=2)
    draw.text((255, 215), "Митохондрия", fill='green', font=font_small)
    
    # Labels
    draw.text((620, 200), "Клеточная мембрана", fill='blue', font=font_small)
    draw.line([(600, 300), (615, 210)], fill='blue', width=1)
    
    img.save(os.path.join(OUTPUT_DIR, "test_biology.png"))
    print("test_biology.png created")

def create_life_activities():
    """Image with realistic texts from different life domains and activities."""
    img = Image.new('RGB', (900, 1200), color='white')
    draw = ImageDraw.Draw(img)
    
    draw.text((50, 30), "Реальные тексты из разных сфер деятельности", fill='black', font=font_large)
    
    y = 90
    
    # Sports news
    draw.text((50, y), "🏃 СПОРТ (новостная статья):", fill='blue', font=font_medium)
    y += 35
    sports_text = [
        "Усэйн Болт установил новый мировой рекорд на дистанции 100 метров — 9.58 секунды.",
        "Чемпионат мира по лёгкой атлетике собрал более 200 спортсменов из 50 стран.",
        "Тренировочный процесс включает кардио, силовые упражнения и восстановление.",
    ]
    for line in sports_text:
        draw.text((70, y), line, fill='black', font=font_small)
        y += 22
    
    y += 15
    # Technology documentation
    draw.text((50, y), "💻 ТЕХНОЛОГИИ (техническая документация):", fill='green', font=font_medium)
    y += 35
    tech_text = [
        "Python 3.11: улучшена производительность на 25%, добавлен режим interpret.",
        "REST API endpoint: GET /api/v1/users возвращает JSON с полями id, name, email.",
        "Docker контейнеризация позволяет развернуть приложение в изолированной среде.",
        "Git commit message: 'Fix authentication bug in login flow (#1234)'",
    ]
    for line in tech_text:
        draw.text((70, y), line, fill='black', font=font_small)
        y += 22
    
    y += 15
    # Science research
    draw.text((50, y), "🔬 НАУКА (научная статья):", fill='purple', font=font_medium)
    y += 35
    science_text = [
        "Абстракт: Исследуется влияние квантовых эффектов на фотосинтез в растениях.",
        "Методология: использован метод CRISPR-Cas9 для редактирования генома.",
        "Результаты: подтверждена гипотеза о квантовой когерентности в биосистемах.",
        "Цитирование: DOI: 10.1038/s41586-023-06726-9, Journal of Physics.",
    ]
    for line in science_text:
        draw.text((70, y), line, fill='black', font=font_small)
        y += 22
    
    y += 15
    # Business report
    draw.text((50, y), "💼 БИЗНЕС (отчёт/презентация):", fill='darkorange', font=font_medium)
    y += 35
    business_text = [
        "Q4 2023: выручка выросла на 35% YoY, достигнув $2.5M ARR.",
        "KPI метрики: MAU 150K, DAU/MAU ratio 45%, churn rate 3.2%.",
        "Стратегия масштабирования: выход на рынки Азии и Латинской Америки.",
        "Инвесторы: Series B раунд привлечено $10M при оценке $80M.",
    ]
    for line in business_text:
        draw.text((70, y), line, fill='black', font=font_small)
        y += 22
    
    y += 15
    # Medical report
    draw.text((50, y), "🏥 МЕДИЦИНА (медицинская карта):", fill='red', font=font_medium)
    y += 35
    medical_text = [
        "Пациент: Иванов И.И., 45 лет. Диагноз: гипертензия II стадии.",
        "Назначение: Лозартан 50mg, 1 раз в день утром после еды.",
        "Анализы: общий анализ крови — Hgb 145 g/L, эритроциты 4.5×10¹²/л.",
        "Рекомендации: контроль АД 2 раза в день, ограничение соли до 5g/сут.",
    ]
    for line in medical_text:
        draw.text((70, y), line, fill='black', font=font_small)
        y += 22
    
    y += 15
    # Legal document
    draw.text((50, y), "⚖️ ЮРИСПРУДЕНЦИЯ (договор):", fill='brown', font=font_medium)
    y += 35
    legal_text = [
        "Договор поставки № 123/2023 от 15.03.2023 г.",
        "Стороны: Поставщик ООО 'Ромашка' и Покупатель АО 'Василёк'.",
        "Предмет: поставка оборудования согласно спецификации (Приложение 1).",
        "Условия оплаты: предоплата 30%, остаток в течение 30 дней после поставки.",
    ]
    for line in legal_text:
        draw.text((70, y), line, fill='black', font=font_small)
        y += 22
    
    y += 15
    # Education course
    draw.text((50, y), "📚 ОБРАЗОВАНИЕ (учебный курс):", fill='teal', font=font_medium)
    y += 35
    education_text = [
        "Модуль 1: Введение в машинное обучение (16 часов).",
        "Лекция 3: Линейная регрессия — MSE loss, gradient descent.",
        "Домашнее задание: реализовать линейную модель на sklearn.",
        "Оценивание: тесты (40%), проекты (40%), участие (20%).",
    ]
    for line in education_text:
        draw.text((70, y), line, fill='black', font=font_small)
        y += 22
    
    y += 15
    # Social media post
    draw.text((50, y), "📱 СОЦСЕТИ (пост):", fill='magenta', font=font_medium)
    y += 35
    social_text = [
        "#tech #innovation #startup — мы запускаем новый продукт!",
        "Присоединяйтесь к нашему вебинару: 25 марта, 19:00 МСК.",
        "Регистрация по ссылке в bio. Будет интересно! 🚀",
        "Репосты приветствуются! #marketing #business #growth",
    ]
    for line in social_text:
        draw.text((70, y), line, fill='black', font=font_small)
        y += 22
    
    y += 15
    # Travel guide
    draw.text((50, y), "✈️ ТУРИЗМ (путеводитель):", fill='olive', font=font_medium)
    y += 35
    travel_text = [
        "Маршрут: Москва — Санкт-Петербург — Хельсинки — Стокгольм.",
        "Визовая поддержка: шенгенская виза оформляется за 15 рабочих дней.",
        "Бюджет: ~150 000 руб на человека (перелёт, проживание, еда).",
        "Сезонность: лучший период для посещения — май-сентябрь.",
    ]
    for line in travel_text:
        draw.text((70, y), line, fill='black', font=font_small)
        y += 22
    
    img.save(os.path.join(OUTPUT_DIR, "test_life_activities.png"))
    print("test_life_activities.png created")

def create_mixed_content():
    """Image combining multiple content types."""
    img = Image.new('RGB', (800, 600), color='white')
    draw = ImageDraw.Draw(img)
    
    # Title
    draw.text((50, 30), "Смешанный контент", fill='black', font=font_large)
    
    # Small table
    draw.text((50, 100), "Таблица:", fill='black', font=font_medium)
    draw.text((50, 140), "A | B | C", fill='black', font=font_small)
    draw.text((50, 165), "1 | 2 | 3", fill='black', font=font_small)
    draw.text((50, 190), "4 | 5 | 6", fill='black', font=font_small)
    
    # Math formula
    draw.text((400, 100), "Формула: E = mc²", fill='black', font=font_medium)
    
    # List
    draw.text((50, 250), "Список:", fill='black', font=font_medium)
    draw.text((70, 285), "• Пункт 1", fill='black', font=font_small)
    draw.text((70, 310), "• Пункт 2", fill='black', font=font_small)
    draw.text((70, 335), "• Пункт 3", fill='black', font=font_small)
    
    # Chemical formula
    draw.text((400, 250), "H₂O", fill='black', font=font_medium)
    
    # Simple graph
    draw.text((50, 400), "График:", fill='black', font=font_medium)
    points = [(100, 550), (200, 500), (300, 450), (400, 480), (500, 420)]
    for i in range(len(points)-1):
        draw.line([points[i], points[i+1]], fill='blue', width=2)
    
    img.save(os.path.join(OUTPUT_DIR, "test_mixed.png"))
    print("test_mixed.png created")

if __name__ == "__main__":
    print("Генерация тестовых изображений...")
    create_table_image()
    create_text_with_formatting()
    create_math_formulas()
    create_diagram()
    create_multicolumn_text()
    create_chemistry_diagram()
    create_organic_structures()
    create_biology_diagram()
    create_life_activities()
    create_mixed_content()
    
    print(f"\nВсе изображения сохранены в: {OUTPUT_DIR}")
    print(f"Количество файлов: {len(os.listdir(OUTPUT_DIR))}")
