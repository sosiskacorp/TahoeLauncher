# Tahoe Liquid Glass Launcher & Shell (`v26.2`)

![Release](https://img.shields.io/badge/Release-v26.2.1-0A84FF?style=for-the-badge)
![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(x64)-0A84FF?style=for-the-badge&logo=windows11)
![Engine](https://img.shields.io/badge/Engine-Native%20WPF%20%2B%20Win32%20DWM-30D158?style=for-the-badge)
![Frame Rate](https://img.shields.io/badge/Frame%20Rate-120--165%2B%20Hz-BF5AF2?style=for-the-badge)
![Zero Deps](https://img.shields.io/badge/.NET-Framework%204.x%20(csc.exe)-5E5CE6?style=for-the-badge)
![License](https://img.shields.io/badge/License-MIT-FFD60A?style=for-the-badge)

**Tahoe Liquid Glass Launcher (`MacOSTahoe.exe`)** — нативная оболочка рабочего стола и среда многозадачности для Windows 10/11 в эстетике **macOS Tahoe & Sequoia Liquid Glass**. Написана целиком на **C# (.NET Framework 4.x) + WPF + Win32/DWM/COM** без сторонних зависимостей, Electron и WebView, и компилируется напрямую системным `csc.exe` в единый компактный бинарник.

> **[Возможности](#-основные-возможности)** · **[Горячие клавиши](#-горячие-клавиши)** · **[Архитектура](#-архитектура-проекта)** · **[Установка и сборка](#-установка-и-сборка)** · **[Релизы](https://github.com/sosiskacorp/TahoeLauncher/releases)**

---

## ✨ Основные возможности

### 1. Dock Liquid Glass (`120–165+ Гц`)
* **Физика увеличения (magnification)** и пружинящая анимация запуска (`bounce`) при клике.
* **Индикаторы запущенных приложений**, динамическое добавление не закреплённых открытых окон, поддержка UAC-повышенных окон и UWP/hosted-приложений.
* **Попапы папок Dock (`DockFolderPopup`)** для быстрого обзора **Рабочего стола** и **Загрузок** с сортировкой по дате/имени/типу и превью миниатюр.
* **Умное скрытие и защита игр**: мгновенно убирается при полноэкранных окнах и играх, не перехватывает фокус и плавно возвращается по нижнему краю (с подавлением в эксклюзивно-полноэкранных играх).

### 2. Верхнее меню (Top Bar), Пункт управления и системные поповеры
* **Резервирование рабочей области (`SPI_SETWORKAREA`)** и удержание окон ниже Top Bar при перетаскивании.
* **Динамическое меню активного приложения**, индикатор **Spaces**, системная телеметрия ОЗУ/раскладки и **OSD HUD** громкости/яркости/режимов.
* **Системные поповеры**: Сеть (Wi-Fi/Ethernet + Bluetooth), Звук (громкость и устройства вывода), Календарь.
* **Now Playing (WinRT SMTC)**: поповер медиаплеера с обложкой, эмбиент-подсветкой под цвет трека, перематываемой шкалой (`InteractiveMediaScrubber`), прыжками ±10с, переключением между несколькими аудиосессиями (`SessionSwitcherBadge`) и живым эквалайзером.
* **Night Shift**: аппаратная мультимониторная калибровка цветовой температуры через Win32 Gamma Ramp с автоматической подстройкой под все подключённые дисплеи и простым переключателем Вкл/Выкл.
* **Focus Mode («Не беспокоить»)** и **мгновенная смена темы Dark / Light** синхронно во всех 23 окнах оболочки через интерфейс `IThemeRefreshable`.

### 3. Многозадачность macOS
* **Mission Control & Spaces (`F3` / `Ctrl+Alt+↑`)**: единый обзор открытых окон с карточками 256×256, закрытием по ховеру, **App Exposé** (`Ctrl+Alt+↓`), созданием/переключением/закрытием виртуальных пространств (`Spaces`), обоями на каждое пространство и привязкой приложений.
* **Постановщик (Stage Manager)**: центральная рабочая сцена + левая полка недавних групп со **3D-стопками окон**, объединением окон в сценарные группы перетаскиванием, автоцентрированием и кнопкой быстрого доступа к рабочему столу.
* **Command + Tab (`Alt+Tab` / `Alt+~`)**: HUD-переключатель приложений со слайдерной пилюлей выбора, быстрыми командами `Q` (закрыть), `H` (свернуть), `Esc` (отмена) и циклированием окон одного приложения по `Alt+~`.
* **Split View и тайлинг (Sequoia)**: интерактивное разделение двух окон с перетаскиваемым стеклянным разделителем (50/50 по двойному клику), а также пресеты тайлинга из Top Bar.

### 4. Продуктивность и рабочий стол
* **Launchpad (`Win`)**: полноэкранный каталог приложений с живым `FileSystemWatcher`-отслеживанием `.lnk` и системных приложений, категориями, избранным и поиском.
* **Spotlight (`Alt+Пробел`)**: двухпанельная командная палитра с поиском приложений и файлов, калькулятором, конвертерами, запуском команд терминала (`$...`) и веб-поиском (`?...`).
* **Quick Look (`Пробел` в Проводнике / на Рабочем столе)**: мгновенный стеклянный предпросмотр изображений, исходного кода/текстов, аудио/видео, папок, ярлыков и архивов.
* **История буфера обмена (`Ctrl+Alt+V`)**: плавающий HUD с закреплением (`Pin`), поиском по тексту, файлам и миниатюрами изображений.
* **Стопки (Desktop Stacks) & Сортировка (`Ctrl+Alt+S` / `Ctrl+Alt+O`)**: группировка значков рабочего стола по типу/дате/тегам в аккуратные стеклянные стопки и выравнивание по сетке (**Clean Up Grid**).
* **Фоновые задачи и системный трей (`Win+B`)**: обзор и управление треевыми процессами (включая прямое открытие меню tray-only приложений вроде `net-merge` без показа стандартной панели задач Windows).

### 5. Центр настроек (`Win+Shift+A`) и автозапуск
* Интерфейс в стиле **System Settings macOS** со встроенной галереей 6K-обоев (**Tahoe**, **Sequoia**, **Sonoma**).
* Управление автозапуском (`AutostartService` через HKCU Run и задачу планировщика с повышенными правами), перезапуск с правами администратора и корректная де-элевация дочерних запусков Проводника.

---

## ⌨ Горячие клавиши

| Сочетание | Действие |
| :--- | :--- |
| **`F3`** / **`Ctrl + Alt + ↑`** | Открыть / закрыть **Mission Control & Spaces** |
| **`Ctrl + Alt + ↓`** | **App Exposé** (группировка окон по приложению) |
| **`Win + Ctrl + ←/→`** / **`Ctrl + Alt + ←/→`** | Переключиться на предыдущее / следующее пространство (**Space**) |
| **`Win + Ctrl + D`** / **`Win + Ctrl + F4`** | Создать новое пространство / закрыть текущее пространство |
| **`Alt + Tab`** | Открыть **Command + Tab** HUD (`Q` — закрыть, `H` — скрыть, `Esc` — отмена) |
| **`Alt + ~` (`Ё`)** | Циклически переключать окна активного приложения (или шаг назад в HUD) |
| **`Win`** *(одиночное)* | Открыть / закрыть полноэкранный лаунчер **«Приложения» (Launchpad)** |
| **`Alt + Пробел`** | Открыть двухпанельный поиск **Spotlight** |
| **`Пробел`** *(Рабочий стол / Explorer)* | **Quick Look** — быстрый предпросмотр выбранного файла или папки |
| **`Ctrl + Alt + V`** | Открыть **Историю буфера обмена** |
| **`Ctrl + Alt + S`** | Включить / выключить **Стопки рабочего стола (Desktop Stacks)** |
| **`Ctrl + Alt + O`** | Упорядочить иконки рабочего стола |
| **`Win + B`** | Открыть окно **Фоновые задачи и системный трей** |
| **`Win + Alt + D`** | Включить / выключить автоскрытие **Dock** |
| **`Win + Shift + A`** | Открыть **Центр настроек лаунчера** |
| **`Esc`** | Закрыть активный оверлей, меню или поповер |

---

## 🧱 Архитектура проекта

```text
TahoeLauncher/
├── src/
│   ├── Program.cs                        # Точка входа (STA, single-instance mutex, crash guard)
│   ├── Models/
│   │   └── LauncherModels.cs             # Конфигурация, модели Dock, Spaces, Stage Manager и каталога
│   ├── Core/
│   │   ├── ShellController.cs            # Жизненный цикл оболочки, конфиг, поповеры, темы, Night Shift
│   │   ├── ShellController.Catalog.cs    # Индексация приложений, FileSystemWatcher и 256px иконки
│   │   ├── ShellController.Dock.cs       # Логика Dock, обход окон, активация и запуск процессов
│   │   ├── ShellController.Fullscreen.cs # Детектор полноэкранных игр/видео и edge-reveal
│   │   ├── ShellController.Spaces.cs     # Spaces, Stage Manager и Split View
│   │   ├── AutostartService.cs           # Автозапуск (Registry Run + повышенная задача schtasks)
│   │   └── NowPlayingManager.cs          # Асинхронный WinRT SMTC-менеджер и экстраполяция прогресса
│   ├── Native/
│   │   ├── NativeMethods.cs              # Win32 P/Invoke, DWM, окна и потокобезопасный кэш имён процессов
│   │   ├── KeyboardHookHost.cs           # Глобальный WH_KEYBOARD_LL в выделенном потоке
│   │   ├── WindowMoveConstraint.cs       # Ограничение перетаскивания окон ниже Top Bar
│   │   ├── DesktopOrganizer.cs           # Сортировка рабочего стола и мульти-слушатель FileSystemWatcher
│   │   ├── NightShiftHelper.cs           # Мультимониторная гамма-коррекция (SetDeviceGammaRamp)
│   │   ├── TrayIconHelper.cs             # UIA/SystrayClass активация треевых приложений
│   │   ├── ShellIconHelper.cs            # Единый экстрактор высокоразрешающих SHIL/jumbo иконок
│   │   ├── ShellLinkHelper.cs            # Резолвер .lnk ярлыков через IShellLinkW / IPersistFile
│   │   ├── ClipboardUtil.cs              # Потокобезопасное копирование текста в буфер с ретраями
│   │   ├── AudioHelper.cs                # Core Audio (громкость / mute / устройства вывода)
│   │   ├── BluetoothHelper.cs            # Управление статусом и переключением Bluetooth
│   │   ├── NetworkHelper.cs              # Статус Wi-Fi / Ethernet и сетевые метрики
│   │   └── SnapHelper.cs                 # Движок тайлинга окон (Sequoia / Split View)
│   ├── Theme/
│   │   ├── IThemeRefreshable.cs          # Полиморфный контракт живого обновления темы
│   │   ├── LiquidGlassTheme.cs           # Система материалов Liquid Glass, SF-иконки и frozen-кисти
│   │   └── AnimationHelper.cs            # 120–165+ Гц пружинные и opacity-анимации
│   └── Views/                            # 23 окна и кастомные контролы на чистом WPF-коде
├── icons/                                # Встроенные иконки приложений и системного трея
├── icons_png/                            # Предподготовленные 256×256 PNG ассеты
├── wallpapers/                           # 6K обои (Tahoe, Sequoia, Sonoma — Dark/Light)
├── build.ps1                             # Сборка MacOSTahoe.exe через встроенный csc.exe (.NET 4.x)
├── apply.ps1                             # Запуск оболочки с замещением нативной панели задач
├── revert.ps1                            # Корректный выход и восстановление панели Windows 11
├── CHANGELOG.md                          # История изменений релизов
└── CONTRIBUTING.md                       # Правила разработки (C# 5.0, /warn:4 /warnaserror+)
```

---

## 🛠 Установка и сборка

### Вариант 1: Готовый релиз
Скачайте `MacOSTahoe.exe` со страницы **[Releases](https://github.com/sosiskacorp/TahoeLauncher/releases/latest)**, поместите рядом папки `icons/`, `icons_png/`, `wallpapers/` из репозитория и запустите `MacOSTahoe.exe` (или `apply.ps1`).

### Вариант 2: Сборка из исходного кода
Внешние SDK и Visual Studio **не требуются** — используется встроенный в Windows компилятор C# `.NET Framework 4.x` (`csc.exe`):

```powershell
git clone https://github.com/sosiskacorp/TahoeLauncher.git
cd TahoeLauncher

# Сборка MacOSTahoe.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Запуск оболочки
powershell -ExecutionPolicy Bypass -File .\apply.ps1
```

Строгая проверка компиляции с нулём предупреждений (`/warn:4 /warnaserror+`) описана в [CONTRIBUTING.md](./CONTRIBUTING.md).

### Выход и восстановление стандартной панели задач Windows 11
Выберите **«Выход из лаунчера»** в левом верхнем меню (логотип ) или в настройках (`Win+Shift+A`), либо выполните:

```powershell
powershell -ExecutionPolicy Bypass -File .\revert.ps1
```

---

## 📄 Лицензия

Распространяется под лицензией [MIT](./LICENSE).
