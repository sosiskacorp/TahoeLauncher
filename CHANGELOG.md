# Changelog

Все заметные изменения проекта документируются в этом файле в формате [Keep a Changelog](https://keepachangelog.com/ru/1.1.0/).

## [v26.3.0] — 2026-12-28

### Добавлено
- **Живые миниатюры окон и DWM-превью**: `WindowThumbnailHelper` (`PrintWindow`) в **Mission Control** и **Stage Manager**, плюс неслоёный хост `DwmPreviewHostWindow` (`DwmRegisterThumbnail`) для живых превью в **Command + Tab** и при наведении на иконки в **Dock**.
- **Полноценный Drag & Drop в Dock**: перетаскивание закреплённых иконок для сортировки, отрыв за пределы полки для открепления, перетаскивание файлов на Корзину, Рабочий стол/Загрузки (перемещение/копирование с `Ctrl`), на приложения (открытие) и закрепление `.exe`/`.lnk`/папок.
- **Мультимониторность (`ScreenHelper`)**: открытие оверлеев на активном мониторе курсора, компактный `SecondaryTopBarWindow` на доп. дисплеях и автоматический перенос Dock на монитор курсора.
- **Аппаратная яркость и батарея**: `BrightnessHelper` (WMI + DDC/CI `dxva2.dll` в фоновом потоке с откатом на `ScreenDimOverlay` по всему `VirtualScreen*`) и `PowerHelper` (индикатор заряда в Top Bar и Пункте управления с уведомлением при низком заряде).
- **Глобальное меню приложений (`GlobalMenuHelper`)**: динамическое чтение классических Win32-меню активного окна (`GetMenu` / `WM_INITMENUPOPUP`) прямо в Top Bar.
- **Баннеры уведомлений Liquid Glass (`NotificationBannerWindow`)**: интерактивные уведомления в правом верхнем углу с уважением к Focus Mode.
- **Spotlight 2.0**: асинхронный поиск по **Windows Search Index (`OleDb`)**, **frecency-ранжирование** (`spotlight_frecency.json`), **fuzzy + Levenshtein + RU↔EN (`ё`/`Ё`)**, поиск открытых окон и закладок Chrome/Edge/Brave/Yandex, расширенные единицы и **конвертер валют** (ЦБ РФ + офлайн-кэш).
- **Quick Look 2.0**: нативный рендер **PDF** через WinRT `Windows.Data.Pdf.PdfDocument`, **подсветка синтаксиса кода**, **Markdown-предпросмотр** (Просмотр/Исходник) и **интерактивное дерево `.zip`-архивов**.
- **Кастомные хоткеи и надёжность конфигурации**: интерактивное переназначение горячих клавиш в `Win+Shift+A` (lock-free скомпилированный снимок в `WH_KEYBOARD_LL`), `SaveConfig` с `FileOptions.WriteThrough` + `Flush(true)` и автовосстановление из `config.json.bak`.
- **Декомпозиция и автоматизация**: разделены на `partial`-модули `DockWindow`, `TopBarWindow`, `SpotlightWindow` и `BackgroundTasksWindow`; добавлены `tests/verify.ps1` и `scripts/package_release.ps1`.

---

## [v26.2.1] — 2026-12-06

### Добавлено
- **Quick Look (`Пробел`)**: мгновенный предпросмотр файлов (изображения, код/текст, медиа, папки, ярлыки, архивы) из Проводника и с Рабочего стола.
- **Clipboard History (`Ctrl+Alt+V`)**: стеклянный HUD буфера обмена с поиском, закреплением элементов (`Pin`) и превью картинок.
- **Desktop Stacks & Auto-Sort (`Ctrl+Alt+S` / `Ctrl+Alt+O`)**: группировка рабочего стола в стопки, сортировка по типу/дате и выравнивание по сетке (**Clean Up Grid**).
- **Dock Folder Popovers**: всплывающие папки «Рабочий стол» и «Загрузки» прямо из Dock с сортировкой и превью миниатюр.
- **Now Playing (WinRT SMTC)**: поповер медиаплеера с эмбиент-подсветкой обложки, перематываемой шкалой прогресса и переключением между аудиосессиями.
- **Sequoia Window Tiling & Focus Mode**: быстрые макеты тайлинга окон и режим «Не беспокоить».
- **Night Shift Hardware Gamma Ramp**: автоматическая мультимониторная тёплая цветокоррекция (`SetDeviceGammaRamp`) с простым переключателем Вкл/Выкл в Пункте управления.
- **Прямой вызов системного трея (`Win+B`)**: активация tray-only приложений (включая прямое открытие меню `net-merge` через `SystrayClass` без всплытия панели задач Windows), поддержка Epic/Discord URI, WindowsApps и elevated-процессов.

### Улучшено и рефакторинг (DRY / KISS / SOLID / YAGNI)
- Добавлен интерфейс `IThemeRefreshable` и реализован во всех 23 окнах и кастомных контролах медиаплеера — полностью удалена рефлексия `InvokeWindowThemeRefresh`.
- Вынесены общие хелперы: `ShellIconHelper`, `ShellLinkHelper`, `ClipboardUtil`, `AutostartService`, `NativeMethods.GetClassNameSafe` и замороженные фабрики кистей/свечений в `LiquidGlassTheme`.
- Монолитный `ShellController.cs` разделён на связные `partial`-модули (`ShellController.cs`, `Catalog`, `Dock`, `Fullscreen`, `Spaces`).
- Удалён неиспользуемый `VirtualDesktopHelper.cs`, устранены дубли кэшей процессов в `DockWindow` и повторный обход окон в `AppSwitcherWindow`.

### Исправлено
- Усилена защита полноэкранных игр и видео: корректное освобождение рабочей области монитора, расширение зажатых borderless-игр и подавление edge-reveal TopBar/Dock.
- Надёжное сокрытие стандартной панели задач Windows при перезапуске `explorer.exe` и корректное сворачивание активного окна повторным кликом в Dock.
- Стабилизирован глобальный перехватчик клавиатуры (`WH_KEYBOARD_LL` в выделенном потоке), MRU-выбор окна в `Alt+Tab` и восстановление отрицательных индексов пространств при старте.

---

## [v26.2.0] — 2026-11-08

### Добавлено
- Первый публичный релиз **Tahoe Liquid Glass Launcher & Shell** (`MacOSTahoe.exe`).
- **Liquid Glass Dock (120–165+ Гц)**, **Top Menu Bar**, **Пункт управления**, **Mission Control & Spaces (`F3`)**, **Stage Manager**, **Command+Tab (`Alt+Tab`)**, **Split View**, **Launchpad (`Win`)**, **Spotlight (`Alt+Space`)**, **Виджеты рабочего стола** и **Центр настроек (`Win+Shift+A`)**.
