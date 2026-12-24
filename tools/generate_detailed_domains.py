#!/usr/bin/env python3
"""Generate detailed individual PDF files for each life activity domain."""

from PIL import Image, ImageDraw, ImageFont
import os

OUTPUT_DIR = r"D:\Projects\AI\MCPserver01\input"
os.makedirs(OUTPUT_DIR, exist_ok=True)

# Try to use Segoe UI for best Unicode support
try:
    font_large = ImageFont.truetype("segoeui.ttf", 36)
    font_medium = ImageFont.truetype("segoeui.ttf", 24)
    font_small = ImageFont.truetype("segoeui.ttf", 18)
    font_tiny = ImageFont.truetype("segoeui.ttf", 14)
    print("Using Segoe UI font")
except:
    try:
        font_large = ImageFont.truetype("arial.ttf", 36)
        font_medium = ImageFont.truetype("arial.ttf", 24)
        font_small = ImageFont.truetype("arial.ttf", 18)
        font_tiny = ImageFont.truetype("arial.ttf", 14)
        print("Using Arial font")
    except:
        font_large = ImageFont.load_default()
        font_medium = ImageFont.load_default()
        font_small = ImageFont.load_default()
        font_tiny = ImageFont.load_default()
        print("Using default font")

def main():
    """Generate all detailed domain PDFs."""
    print("Генерация детализированных PDF по сферам деятельности...")
    create_sport_detailed()
    create_tech_detailed()
    create_science_detailed()
    create_business_detailed()
    create_medical_detailed()
    create_legal_detailed()
    create_education_detailed()
    create_social_media_detailed()
    create_tourism_detailed()
    
    print(f"\nВсе файлы сохранены в: {OUTPUT_DIR}")
    print(f"Создано individual PDF: 9 файлов")

def create_sport_detailed():
    """Detailed sports domain text."""
    img = Image.new('RGB', (900, 1400), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 30
    draw.text((50, y), "🏃 СПОРТ И ЛЁГКАЯ АТЛЕТИКА", fill='blue', font=font_large)
    y += 60
    
    sections = [
        ("Олимпийские игры:", [
            "Лондон 2012: Усэйн Болт установил 3 новых мировых рекорда (100м, 200м, эстафета 4×100м)",
            "Рио 2016:首次 выступление России под нейтральным флагом после допингового скандала",
            "Токио 2020 (2021): пандемия - без зрителей, 11 000运动员, 339 наград",
            "Париж 2024: первые соревнования по сёрфингу во Франции, скейтбордингу, спортивной ходьбе",
        ]),
        ("Рекорды мира (актуальные на 2024):", [
            "100 м: 9.58 сек — Усэйн Болт (Ямайка, 2009, Берлин)",
            "200 м: 19.19 сек — Усэйн Болт (2009, Берлин)",
            "Марафон: 2:01:39 — Элиуд Кипчоге (Кения, 2018, Лондон)",
            "Прыжок в длину: 8.95 м — Майк Пауэлл (США, 1991, Токио)",
            "Прыжок с шестом: 6.18 м — Дюплант Рено (Франция, 2020)",
        ]),
        ("Виды спорта в программе Игр:", [
            "Лёгкая атлетика: 48 дисциплин (бег, ходьба, прыжки, метания, многоборье)",
            "Плавание: 35 дисциплин (кроль, брасс, баттерфляй, комплексное, эстафеты)",
            "Тяжёлая атлетика: 10 весовых категорий (до 61 кг до.superтяжёлого +109 кг)",
            "Борьба: 18 дисциплин (вольная и греко-римская, до 97 кг)",
            "Стрельба: 15 дисциплин (пистолет, винтовка, стендовая пушка)",
        ]),
        ("Тренировочный процесс:", [
            "Периодизация: подготовительный / соревновательный / переходный периоды",
            "SIH (специальная интегральная выносливость): Мичурин, Платонов, Верхошанский",
            "Восстановление: ледяные ванны, массаж, сон 8-10 часов, питание",
            "Питание: сложные углеводы (60%), белки (25%), жиры (15%), вода 2-3 л/день",
        ]),
        ("Футбол:", [
            "ЧМ по футболу: 32 команды, групповой этап + плей-офф, мяч Adidas",
            "ЛЧ (Лига чемпионов): 32 клуба, 6 раундов, финал в нейтральном городе",
            "АПЛ (Английская Премьер-лига): 20 команд, 38 туров, топ-4 в ЛЧ",
            "РПЛ (Российская Премьер-лига): 16 команд, 30 туров, вылет 2 команды",
        ]),
        ("Йога и фитнес:", [
            "Асаны: поза stability, balanced, strength, flexibility",
            "Пранаяма: дыхание (капалабхати, нади шодхана, уддайи)",
            "Медитация: концентрация, осознанность, мантры",
            "HIIT: высокоинтенсивные интервальные тренировки (20-30 мин)",
            "Кроссфит: функциональные тренировки (clean & jerk, snatch, muscle-up)",
        ]),
    ]
    
    for title, items in sections:
        draw.text((50, y), title, fill='blue', font=font_medium)
        y += 30
        for item in items:
            draw.text((70, y), "• " + item, fill='black', font=font_small)
            y += 22
        y += 15
    
    img.save(os.path.join(OUTPUT_DIR, "sport_detailed.pdf"), save_all=True)
    print("sport_detailed.pdf created")

def create_tech_detailed():
    """Detailed technology domain text."""
    img = Image.new('RGB', (900, 1400), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 30
    draw.text((50, y), "💻 ТЕХНОЛОГИИ И IT", fill='green', font=font_large)
    y += 60
    
    sections = [
        ("Языки программирования:", [
            "Python: интерпретируемый, динамическая типизация, PEP 8, виртуальные окружения",
            "JavaScript: ES6+ (async/await, modules, classes), Node.js runtime, npm ecosystem",
            "Java: JVM, строгая типизация, Spring Boot, Maven/Gradle, enterprise级",
            "Go (Golang): компилируемый, goroutines, channels, Docker/Kubernetes native",
            "Rust: systems programming, ownership, borrow checker, zero-cost abstractions",
            "C++: производительность, STL, templates, memory management, game dev",
        ]),
        ("Веб-разработка:", [
            "Frontend: React, Vue, Angular, TypeScript, Webpack, Vite",
            "Backend: Node.js, Django, FastAPI, Spring Boot, Express, NestJS",
            "Базы данных: PostgreSQL, MySQL, MongoDB, Redis, Elasticsearch",
            "API: REST, GraphQL, gRPC, WebSocket, Serverless (AWS Lambda, Vercel)",
            "DevOps: Docker, Kubernetes, CI/CD (GitHub Actions, GitLab CI), monitoring",
        ]),
        ("Искусственный интеллект:", [
            "ML: supervised/unsupervised/reinforcement learning, sklearn, XGBoost",
            "DL: TensorFlow, PyTorch, Keras, CNN, RNN, LSTM, transformers",
            "NLP: BERT, GPT, transformers, tokenization, embeddings, attention",
            "CV: object detection (YOLO, SSD), segmentation, OCR, face recognition",
            "MLOps: model serving, A/B testing, drift detection, feature stores",
        ]),
        ("Blockchain и криптография:", [
            "Bitcoin: блокчейн, Proof-of-Work, halving каждые 210 000 блоков",
            "Ethereum: smart contracts, Solidity, ERC-20/721 tokens, dApps",
            "DeFi: decentralized finance, AMM, liquidity pools, yield farming",
            "NFT: ERC-721, метаданные, IPFS, цифровое искусство, токенизация",
            "Криптобиржи: Binance, Coinbase, Kraken, спотовая торговля, фьючерсы",
        ]),
        ("IoT и умный дом:", [
            "Протоколы: MQTT, CoAP, Zigbee, Z-Wave, LoRaWAN",
            "Устройства: датчики (температура, влажность, движение), умные лампы, замки",
            "Платформы: Home Assistant, OpenHAB, Alexa, Google Home",
            "Безопасность: шифрование, SSL/TLS, двухфакторная аутентификация",
            "Индустрия 4.0: предиктивное обслуживание, цифровые двойники, IIoT",
        ]),
        ("Разработка ПО:", [
            "Git: commit, branch, merge, rebase, pull request, code review",
            "Agile: Scrum (спринты, daily, retrospectiva), Kanban (WIP limits, flow)",
            "Тестирование: unit tests, integration tests, E2E, TDD, BDD",
            "Архитектура: MVC, MVVM, microservices, monolith vs microservices",
            "Документация: README, API docs (Swagger/OpenAPI), contributing guides",
        ]),
    ]
    
    for title, items in sections:
        draw.text((50, y), title, fill='green', font=font_medium)
        y += 30
        for item in items:
            draw.text((70, y), "• " + item, fill='black', font=font_small)
            y += 22
        y += 15
    
    img.save(os.path.join(OUTPUT_DIR, "tech_detailed.pdf"), save_all=True)
    print("tech_detailed.pdf created")

def create_science_detailed():
    """Detailed science domain text."""
    img = Image.new('RGB', (900, 1400), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 30
    draw.text((50, y), "🔬 НАУКА И ИССЛЕДОВАНИЯ", fill='purple', font=font_large)
    y += 60
    
    sections = [
        ("Физика:", [
            "Квантовая механика: принцип неопределённости Гейзенберга, волновая функция, суперпозиция",
            "Общая теория относительности: искривление пространства-времени, гравитационные волны (LIGO)",
            "Стандартная модель: кварки, лептоны, бозоны, бозон Хиггса (2012, CERN)",
            "Космология: тёмная материя (~27%), тёмная энергия (~68%), обычная материя (~5%)",
            "Эксперименты: большой адронный коллайдер (LHC), детекторы нейтрино, гравитационные волны",
        ]),
        ("Химия:", [
            "Органический синтез: замещение, присоединение, элиминирование, переупорядочивание",
            "Катализ: гомогенный/гетерогенный, ферменты, фотокатализ, электрокатализ",
            "Полимеризация: радикальная, ионная, координационная, Ziegler-Natta",
            "Аналитическая химия: спектроскопия (ЯМР, ИК, масс-спектрометрия), хроматография",
            "Зелёная химия: safer solvents, atom economy, renewable feedstocks",
        ]),
        ("Биология и биотехнологии:", [
            "Молекулярная биология: ДНК → РНК → белок (центральная догма)",
            "Генетика: редактирование генома CRISPR-Cas9, генная терапия, ГМО",
            "Клеточные технологии: сте-ми,诱导 pluripotent cells, tissue engineering",
            "Микробиология: bacteria, viruses, fermentation, antibiotics, vaccine development",
            "Эволюция: естественный отбор, генетический дрейф, видообразование, филогенез",
        ]),
        ("Астрономия и космос:", [
            "Экзопланеты: метод транзитов (Kepler, TESS), лучевой скорости (HARPS)",
            "Чёрные дыры: горизонт событий, аккреционный диск, jet streams, Hawking radiation",
            "Нейтронные звёзды: пульсары, магнетары, сверхновые (type Ia, II)",
            "Галактики: спиральные, эллиптические, неправильные, столкновения галактик",
            "Космические миссии: Voyager 1/2, New Horizons, James Webb Space Telescope",
        ]),
        ("Математика:", [
            "Теория чисел: простые числа, великая теория чисел, криптография (RSA)",
            "Топология: топологические пространства, гомологии, фундаментальная группа",
            "Статистика и вероятности: нормальное распределение, центральная предельная теорема",
            "Дискретная математика: графы, комбинаторика, теория игр, булева алгебра",
            "Машинное обучение: линейная/логистическая регрессия, SVM, random forests, нейросети",
        ]),
        ("Методология науки:", [
            "Научный метод: наблюдение → гипотеза → эксперимент → анализ → вывод",
            "Публикации: peer review, impact factor, h-index, SCI/Scopus/WoS",
            "Цитирование: DOI, Google Scholar, ResearchGate, Academia.edu",
            "Гранты: РФФИ, РНФ, ERC, NSF, Horizon 2020, industry partnerships",
            "Открытая наука: open access, preprints (arXiv, bioRxiv), data repositories",
        ]),
    ]
    
    for title, items in sections:
        draw.text((50, y), title, fill='purple', font=font_medium)
        y += 30
        for item in items:
            draw.text((70, y), "• " + item, fill='black', font=font_small)
            y += 22
        y += 15
    
    img.save(os.path.join(OUTPUT_DIR, "science_detailed.pdf"), save_all=True)
    print("science_detailed.pdf created")

def create_business_detailed():
    """Detailed business domain text."""
    img = Image.new('RGB', (900, 1400), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 30
    draw.text((50, y), "💼 БИЗНЕС И ЭКОНОМИКА", fill='darkorange', font=font_large)
    y += 60
    
    sections = [
        ("Стартапы и венчурное финансирование:", [
            "Seed раунд: $50K-$2M, проверка концепции, MVP, первые клиенты",
            "Series A: $2M-$15M, масштабирование, команда, product-market fit",
            "Series B: $15M-$50M, экспансия, новые рынки, M&A",
            "IPO: выход на биржу (NASDAQ, NYSE), публичная отчётность, SEC",
            "Акселераторы: Y Combinator, 500 Startups, Techstars, 10-15% equity",
        ]),
        ("Маркетинг и продажи:", [
            "Digital marketing: SEO (on-page/off-page), SEM (Google Ads), SMM",
            "Контент-маркетинг: блоги, видео (YouTube), подкасты, email-рассылки",
            "CRM: Salesforce, HubSpot, Pipedrive, lead scoring, pipeline management",
            "Аналитика: GA4, Mixpanel, Amplitude, A/B тестирование, когорты",
            "Воронка продаж: awareness → interest → decision → action → retention",
        ]),
        ("Финансы и инвестиции:", [
            "Акции: голубые фишки, growth stocks, value stocks, дивидендные",
            "Облигации: ОФЗ, корпоративные, municipal bonds, YTM, duration",
            "Криптовалюты: Bitcoin, Ethereum, stablecoins, DeFi, NFT",
            "Недвижимость: жилая, коммерческая, REITs, flip, rental income",
            "Валютные операции: FOREX, спот, форварды, опционы, хеджирование",
        ]),
        ("Менеджмент и управление:", [
            "Agile: Scrum (спринты 2-нед, daily 15мин, retrospectiva), Kanban (WIP limits)",
            "Lean startup: build-measure-learn, MVP, pivot, validated learning",
            "OKR: Objectives and Key Results, квартальные цели, измеримые результаты",
            "KPI: ключевые показатели эффективности, balancing scorecard",
            "Управление командами: remote work, async communication, culture fit",
        ]),
        ("E-commerce и ритейл:", [
            "Маркетплейсы: Amazon, eBay, Alibaba, Wildberries, Ozon",
            "DTC (direct-to-consumer): Shopify, собственный сайт, брендинг",
            "Логистика: FBA (Fulfillment by Amazon), 3PL, last mile delivery",
            "Платёжные системы: Stripe, PayPal, ЮKassa, SberPay, криптовалюты",
            "Аналитика: конверсия, средний чек, LTV, CAC, retention rate",
        ]),
        ("Экономика и макротенды:", [
            "ВВП: номинальный vs реальный, дефлятор, паритет покупательной способности",
            "Инфляция: ИПЦ, базовая инфляция, гиперинфляция, дефляция",
            "Безработица: фрикционная, структурная, циклическая, сезонная",
            "Центральные банки: ставка ФРС, ЕЦБ, ЦБ РФ, количественное смягчение",
            "Глобальные тренды: деглобализация, nearshoring, friend-shoring",
        ]),
    ]
    
    for title, items in sections:
        draw.text((50, y), title, fill='darkorange', font=font_medium)
        y += 30
        for item in items:
            draw.text((70, y), "• " + item, fill='black', font=font_small)
            y += 22
        y += 15
    
    img.save(os.path.join(OUTPUT_DIR, "business_detailed.pdf"), save_all=True)
    print("business_detailed.pdf created")

def create_medical_detailed():
    """Detailed medical domain text."""
    img = Image.new('RGB', (900, 1400), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 30
    draw.text((50, y), "🏥 МЕДИЦИНА И ЗДРАВООХРАНЕНИЕ", fill='red', font=font_large)
    y += 60
    
    sections = [
        ("Диагностика и диагностика:", [
            "Общий анализ крови: гемоглобин, эритроциты, лейкоциты, тромбоциты, СОЭ",
            "Биохимия: общий билирубин, АЛТ, АСТ, мочевина, креатинин, глюкоза",
            "Инструментальные: ЭКГ, ЭЭГ, УЗДГ, ФГДС, КТ, МРТ, ПЭТ",
            "Скрининг: маммография, колоноскопия, ПСА, тесты на ВИЧ/гепатиты",
            "Генетические тесты: ПЦР, секвенирование, carrier screening, pharmacogenomics",
        ]),
        ("Терапия и лечение:", [
            "Медикаментозная терапия: antibiotics, analgesics, antihypertensives, statins",
            "Хирургия: плановая, экстренная, лапароскопическая, роботическая",
            "Реабилитация: ЛФК, массаж, физиотерапия, эрготерапия",
            "Паллиативная помощь: обезболивание, symptom management, quality of life",
            "Телемедицина: онлайн-консультации, monitor wearables, e-prescriptions",
        ]),
        ("Заболевания и категории:", [
            "Сердечно-сосудистые: ИБС, аритмия, Heart failure, hypertension",
            "Эндокринология: сахарный диабет (тип 1/2), гипотиреоз, ожирение",
            "Онкология: рак лёгких/молочницы/кишечника, скрининг, стадирование",
            "Инфекционные болезни: грипп, ОРВИ, туберкулёз, ВИЧ/SPID",
            "Неврология: инсульт, эпилепсия, болезнь Паркинсона, деменция",
        ]),
        ("Общественное здоровье:", [
            "Эпидемиология: распространение diseases, R0, летальность, выживаемость",
            "Профилактика: вакцинация, скрининг, health education, sanitation",
            "Гигиена: sanitations norms, water quality, air quality, food safety",
            "Охрана материнства и детства: пренатальный уход, скрининги, pediatrics",
            "Здоровье населения: показатели смертности, morbidity, life expectancy",
        ]),
        ("Фармация и лекарства:", [
            "МНН (международные непатентованные названия): generic vs brand",
            "Фармакокинетика: всасывание, распределение, метаболизм, выведение (ADME)",
            "Фармакодинамика: механизм действия, receptor binding, dose-response",
            "Побочные эффекты: allergic reactions, contraindications, interactions",
            "Регуляция: FDA, EMA, Минздрав, регистрация, клинические исследования",
        ]),
        ("Медицинская документация:", [
            "Медицинская карта: анамнез, diagnosis, treatment plan, progress notes",
            "Направления: больничный лист, справка, рецепт, направление к specialist",
            "Статистика: incidence, prevalence, mortality, survival rates",
            "Кодирование: МКБ-10 (болезни), номенклатура услуг, DRG groups",
            "Юридические аспекты: врачебная тайна, информированное согласие, insurance",
        ]),
    ]
    
    for title, items in sections:
        draw.text((50, y), title, fill='red', font=font_medium)
        y += 30
        for item in items:
            draw.text((70, y), "• " + item, fill='black', font=font_small)
            y += 22
        y += 15
    
    img.save(os.path.join(OUTPUT_DIR, "medical_detailed.pdf"), save_all=True)
    print("medical_detailed.pdf created")

def create_legal_detailed():
    """Detailed legal domain text."""
    img = Image.new('RGB', (900, 1400), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 30
    draw.text((50, y), "⚖️ ЮРИСПРУДЕНЦИЯ И ПРАВО", fill='brown', font=font_large)
    y += 60
    
    sections = [
        ("Договорное право:", [
            "Купля-продажа: переход права собственности, guarantee, warranty",
            "Аренда: срок, плата, залог, расторжение, субаренда",
            "Подряд: смета, сроки, приёмка работ, гарантия качества",
            "Поставка: спецификация, график поставок, неустойка, форс-мажор",
            "Линцензия: интеллектуальная собственность, роялти, exclusivity",
        ]),
        ("Гражданский процесс:", [
            "Исковое заявление: цена иска, подсудность, ходатайства",
            "Доказательства: письменные, вещественные, свидетельские, expert testimony",
            "Суде разбирательство: primase hearing, trial, judgment, appeal",
            "Исполнение решения: приставы, arrest assets, enforcement proceedings",
            "Мировое соглашение: mediation, settlement, arbitration clause",
        ]),
        ("Уголовное право:", [
            "Преступления: небольшой/средней/тяжкой/особо тяжкой степени",
            "Наказание: штраф, обязательные/исправительные/принудительные работы",
            "Лишение свободы: срок, УДО, амнистия, УДО condition",
            "Процесс: следствие, суд присяжных, appellate review, cassation",
            "Адвокатская тайна: privilege, confidentiality, professional ethics",
        ]),
        ("Корпоративное право:", [
            "ООО: учредительные документы, уставный капитал, участники",
            "АО: эмиссия акций, реестродержатель, совет директоров",
            "Сделки: крупные сделки, Заинтересованность, одобрение",
            "Реорганизация: слияние, присоединение, разделение, выделение",
            "Ликвидация: ликвидационный баланс,债权人, регистрация",
        ]),
        ("Налоговое право:", [
            "НДС: 20%/10%/0%, вычеты, декларации, раздельный учёт",
            "Налог на прибыль: 20%, расходы, убытки, перенос на будущее",
            "НДФЛ: 13%/15%, tax residency, double taxation treaties",
            "УСН: 6% (доходы) / 15% (доходы-расходы), лимиты, переход",
            "Трансграничное налогообложение: CFC, transfer pricing, BEPS",
        ]),
        ("Трудовое право:", [
            "Трудовой договор: срок, испытательный срок, режим работы",
            "Зарплата: МРОТ, районные коэффициенты, северные надбавки",
            "Отпуск: 28 календарных дней, uncompensated leave, график отпусков",
            "Увольнение: по собственному желанию, сокращение, нарушение",
            "Охрана труда: инструктажи, СИЗ, расследование несчастных случаев",
        ]),
    ]
    
    for title, items in sections:
        draw.text((50, y), title, fill='brown', font=font_medium)
        y += 30
        for item in items:
            draw.text((70, y), "• " + item, fill='black', font=font_small)
            y += 22
        y += 15
    
    img.save(os.path.join(OUTPUT_DIR, "legal_detailed.pdf"), save_all=True)
    print("legal_detailed.pdf created")

def create_education_detailed():
    """Detailed education domain text."""
    img = Image.new('RGB', (900, 1400), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 30
    draw.text((50, y), "📚 ОБРАЗОВАНИЕ И ОБУЧЕНИЕ", fill='teal', font=font_large)
    y += 60
    
    sections = [
        ("Высшее образование:", [
            "Бакалавриат: 4 года очно/заочно, 240-300 ECTS кредитов, GPA",
            "Магистратура: 2 года, профильная специализация, research track",
            "Аспирантура/ординатура: 3-4 года, кандидатская диссертация, защита",
            "Госэкзамены и защита ВКР: комиссия, нормоконтроль, антиплагиат",
            "Диплом с отличием: красный диплом, honours, summa cum laude",
        ]),
        ("Онлайн-образование:", [
            "MOOC platforms: Coursera, edX, FutureLearn, Открытое образование",
            "Специализации: Google Data Analytics, Yandex Practicum, Skillbox",
            "Микрообучение: short courses, nano-degrees, badges, certificates",
            "Адаптивное обучение: AI-powered personalized learning paths",
            "Геймификация: points, leaderboards, quests, virtual badges",
        ]),
        ("Методика преподавания:", [
            "Блумova таксономия: знание → понимание → применение → анализ → синтез → оценка",
            "Активные методы: case study, role-play, debate, project-based learning",
            "Оценивание: формative/summative assessment, rubrics, peer review",
            "Обратная связь: feedback sandwich, growth mindset, actionable comments",
            "Инклюзия: special needs, universal design for learning (UDL)",
        ]),
        ("Технологии в образовании:", [
            "LMS: Moodle, Canvas, Blackboard, Google Classroom",
            "Видеоконференции: Zoom, Microsoft Teams, WebEx, breakout rooms",
            "Интерактивные доски: Miro, MURAL, Google Jamboard",
            "VR/AR: виртуальные лаборатории, augmented reality textbooks",
            "Аналитика обучения: learning analytics, dropout prediction",
        ]),
        ("Образование взрослых:", [
            "Профессиональная переподготовка: 500+ часов, диплом МРО",
            "Повышение квалификации: 16-144 часа, удостоверение установленного образца",
            "Стажировки: workplace learning, mentorship, coaching",
            "Непрерывное образование: lifelong learning, reskilling, upskilling",
            "Карьерные центры: resume workshops, interview prep, networking",
        ]),
        ("Образовательные стандарты:", [
            "ФГОС: федеральные государственные образовательные стандарты",
            "Квалификационные рамки: EQF (Europa), DQRF (Russia), NQF",
            "Аккредитация: государственная аккредитация программ",
            "Рейтинги вузов: предметные рейтинги, QS, THE, ARWU",
            "Признание дипломов: нострификация, ENIC-NARIC, apostille",
        ]),
    ]
    
    for title, items in sections:
        draw.text((50, y), title, fill='teal', font=font_medium)
        y += 30
        for item in items:
            draw.text((70, y), "• " + item, fill='black', font=font_small)
            y += 22
        y += 15
    
    img.save(os.path.join(OUTPUT_DIR, "education_detailed.pdf"), save_all=True)
    print("education_detailed.pdf created")

def create_social_media_detailed():
    """Detailed social media domain text."""
    img = Image.new('RGB', (900, 1400), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 30
    draw.text((50, y), "📱 СОЦИАЛЬНЫЕ СЕТИ И MARKETING", fill='magenta', font=font_large)
    y += 60
    
    sections = [
        ("Социальные платформы:", [
            "ВКонтакте: таргетированная реклама, сообщества, сторис, клипы",
            "Telegram: каналы, чаты, боты, Premium, TON блокчейн",
            "Instagram: посты, reels, stories, shoppable posts, insights",
            "TikTok: viral videos, trends, challenges, TikTok Ads",
            "LinkedIn: профессиональный нетворкинг, company pages",
        ]),
        ("Контент-стратегия:", [
            "Контент-план: editorial calendar, themes, posting schedule",
            "Визуальный контент: инфографика, memes, before/after, carousels",
            "Видео: short-form (TikTok, Reels), long-form (YouTube), live streams",
            "User-generated content: репосты, отзывы, contest entries",
            "Виральный контент: hooks, emotional triggers, shareability",
        ]),
        ("Таргетированная реклама:", [
            "Аудитории: core targets, lookalike audiences, retargeting",
            "Бюджет: CPM, CPC, CPA, daily lifetime budgets",
            "Креативы: A/B testing, ad copy, visuals, CTAs",
            "Пиксели: Facebook Pixel, VK Pixel, conversion tracking",
            "Ретаргетинг: dynamic ads, abandoned cart, website visitors",
        ]),
        ("Аналитика и метрики:", [
            "Reach: охват, unique viewers, impressions",
            "Engagement: likes, comments, shares, saves, click-through rate",
            "Conversions: lead generation, sales, app installs, sign-ups",
            "Sentiment analysis: brand mentions, reputation monitoring",
            "ROI: return on investment, ROAS, customer lifetime value",
        ]),
        ("SMM стратегия:", [
            "Brand voice: tone of voice, persona, brand personality",
            "Community management: response time, moderation, engagement",
            "Influencer marketing: micro/macro influencers, brand advocacy",
            "Hashtag strategy: branded hashtags, trending topics",
            "Crisis management: negative feedback, apology posts, damage control",
        ]),
        ("Будущее соцсетей:", [
            "Metaverse: virtual worlds, avatar-based social interaction",
            "Web3: decentralization, blockchain identity, token-gated communities",
            "AI-generated content: synthetic media, deepfakes, chatbots",
            "Privacy: end-to-end encryption, data sovereignty, GDPR",
            "Short-video dominance: TikTok effect, attention spans",
        ]),
    ]
    
    for title, items in sections:
        draw.text((50, y), title, fill='magenta', font=font_medium)
        y += 30
        for item in items:
            draw.text((70, y), "• " + item, fill='black', font=font_small)
            y += 22
        y += 15
    
    img.save(os.path.join(OUTPUT_DIR, "social_media_detailed.pdf"), save_all=True)
    print("social_media_detailed.pdf created")

def create_tourism_detailed():
    """Detailed tourism domain text."""
    img = Image.new('RGB', (900, 1400), color='white')
    draw = ImageDraw.Draw(img)
    
    y = 30
    draw.text((50, y), "✈️ ТУРИЗМ И ПУТЕШЕСТВИЯ", fill='olive', font=font_large)
    y += 60
    
    sections = [
        ("Визовый режим:", [
            "Шенген: единая виза, 90 дней / 180, консульские сборы",
            "Виза по прибытию: eVISA, visa on arrival, border crossings",
            "Безвизовые режимы: Турция, Египет, ОАЭ, Таиланд (для РФ)",
            "Рабочие визы: permission to work, sponsorship, permits",
            "Студенческие визы: учебное заведение, financial proof, health insurance",
        ]),
        ("Транспорт и логистика:", [
            "Авиaperевозки: economy/business/first class, layovers, codeshares",
            "Ж/д билеты: РЖД, Eurail, Interrail, sleeper trains",
            "Автобусы: FlixBus, Eurolines, Blablacar, car sharing",
            "Аренда авто: local vs international driving permit, insurance",
            "Круизы: cabins, all-inclusive, shore excursions, loyalty programs",
        ]),
        ("Проживание:", [
            "Отели: звёзды, all-inclusive, boutique, aparthotels",
            "Хостелы: dormitories, private rooms, social spaces",
            " Airbnb/Booking: entire places, private rooms, shared spaces",
            "Кемпинги: RV parks, tent sites, glamping",
            "Особые варианты: house sitting, work exchange, couch surfing",
        ]),
        ("Типы туризма:", [
            "Пляжный: море, солнце, водные виды спорта",
            "Горный: альпинизм, треккинг, ski resorts",
            "Экотуризм: nature reserves, national parks, sustainable travel",
            "Гастрономический: food tours, cooking classes, wine tasting",
            "Культурный: museums, historical sites, festivals, UNESCO",
        ]),
        ("Бюджет и планирование:", [
            " Early booking: скидки за раннее бронирование, last-minute deals",
            "Сезонность: high/shoulder/low season, pricing fluctuations",
            "Страхование: medical coverage, trip cancellation, baggage loss",
            "Валютные операции: exchange rates, cash vs cards, crypto",
            "Роуминг: roaming charges, local SIM, eSIM, Wi-Fi calling",
        ]),
        ("Устойчивый туризм:", [
            "Overtourism: Venice, Barcelona, Maya Bay restrictions",
            "Eco-certifications: Green Key, EarthCheck, LEED",
            "Community-based tourism: local ownership, cultural respect",
            "Carbon offsetting: flight emissions, tree planting",
            "Regenerative tourism: leave it better than you found it",
        ]),
    ]
    
    for title, items in sections:
        draw.text((50, y), title, fill='olive', font=font_medium)
        y += 30
        for item in items:
            draw.text((70, y), "• " + item, fill='black', font=font_small)
            y += 22
        y += 15
    
    img.save(os.path.join(OUTPUT_DIR, "tourism_detailed.pdf"), save_all=True)
    print("tourism_detailed.pdf created")
    print("Генерация детализированных PDF по сферам деятельности...")
    create_sport_detailed()
    create_tech_detailed()
    create_science_detailed()
    create_business_detailed()
    create_medical_detailed()
    create_legal_detailed()
    create_education_detailed()
    create_social_media_detailed()
    create_tourism_detailed()
    
    print(f"\nВсе файлы сохранены в: {OUTPUT_DIR}")
    print(f"Создано individual PDF: 9 файлов")

if __name__ == "__main__":
    main()