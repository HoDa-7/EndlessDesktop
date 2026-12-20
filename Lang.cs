using System.Collections.Generic;
using System.Linq;

namespace EndlessDesktop;

/// Локализация. Чтобы добавить язык — допишите словарь в Languages
/// и код в Codes. Всё остальное подхватится автоматически.
public static class Lang
{
    public static string CurrentCode { get; private set; } = "ru";
    public static Dictionary<string, string> Strings { get; private set; } = Ru();

    /// Порядок = порядок в выпадающем списке настроек.
    public static readonly (string Code, string Title)[] Codes =
    {
        ("ru", "Русский"), ("en", "English"), ("uk", "Українська"), ("pl", "Polski"),
        ("de", "Deutsch"), ("es", "Español"), ("fr", "Français"), ("it", "Italiano"),
        ("pt", "Português"), ("zh", "中文")
    };

    static Lang() => SetLanguage("ru");

    public static void SetLanguage(string code)
    {
        CurrentCode = Codes.Any(c => c.Code == code) ? code : "en";
        Strings = CurrentCode switch
        {
            "ru" => Ru(), "uk" => Uk(), "pl" => Pl(), "de" => De(), "es" => Es(),
            "fr" => Fr(), "it" => It(), "pt" => Pt(), "zh" => Zh(), _ => En()
        };
    }

    private static Dictionary<string, string>? _enFallback;

    /// Кнопки диалогов. Хранятся отдельно от словарей языков: их немного, и они должны быть
    /// одинаковыми во всех окнах (раньше кнопки MessageBox локализовала сама Windows).
    private static readonly Dictionary<string, (string Ru, string En)> Buttons = new()
    {
        ["Ok"] = ("ОК", "OK"),
        ["Yes"] = ("Да", "Yes"),
        ["No"] = ("Нет", "No"),
        ["Cancel"] = ("Отмена", "Cancel"),
        ["ChooseFolder"] = ("Выбрать", "Select"),
        ["ChooseFolderTitle"] = ("Выбор папки", "Select Folder"),
        ["NewFolder"] = ("Новая папка", "New folder"),
        ["NewFolderName"] = ("Имя новой папки", "New folder name"),
        ["FolderEmpty"] = ("В этой папке пока нет папок", "No folders here yet"),
        ["Drives"] = ("Диски", "Drives"),
        ["Folders"] = ("Папки", "Folders"),
        ["Browse"] = ("Обзор", "Browse"),
        ["FilesCount"] = ("Файлов: {0}", "Files: {0}"),
        ["FolderExists"] = ("Папка «{0}» уже существует", "Folder «{0}» already exists"),
        ["FolderInvalidName"] = ("Недопустимые символы в имени папки", "Invalid characters in folder name"),
        ["FolderNotLoaded"] = ("Папка не найдена", "Folder not found"),
        ["WallpaperFolderPrompt"] = ("Выберите папку с обоями", "Choose a wallpaper folder"),
        ["WallpaperFolderSet"] = ("Папка обоев выбрана", "Wallpaper folder set")
    };

    /// Раньше при отсутствии ключа каждый вызов создавал новый словарь En() (сотни записей) —
    /// а Get() вызывается прямо из отрисовки каждого кадра. Теперь запасной словарь создаётся один раз.
    public static string Get(string key)
    {
        if (Strings.TryGetValue(key, out var v)) return v;
        if (Buttons.TryGetValue(key, out var b)) return CurrentCode is "ru" or "uk" ? b.Ru : b.En;
        _enFallback ??= En();
        return _enFallback.TryGetValue(key, out var fb) ? fb : key;
    }

    /// Тот же поиск, но с подстановкой аргументов ({0}, {1}, …) в найденную строку.
    public static string Get(string key, params object[] args)
    {
        string s = Get(key);
        return args.Length == 0 ? s : string.Format(s, args);
    }

    /// Короткий перевод для новых строк: русский/украинский → ru, остальные языки → en.
    public static string Tr(string ru, string en) => CurrentCode is "ru" or "uk" ? ru : en;

    // ── Русский ────────────────────────────────────────────────
    private static Dictionary<string, string> Ru() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="Открыть", ["Exit"]="Выход",
        ["AddWidget"]="Добавить виджет", ["AddNote"]="Добавить заметку", ["AddZone"]="Добавить зону",
        ["Settings"]="Настройки...", ["Actions"]="Действия с окном", ["Pin"]="Закрепить поверх", ["Unpin"]="Открепить",
        ["Maximize"]="Открыть", ["Minimize"]="Свернуть", ["Close"]="Закрыть",
        ["Align"]="Выровнять", ["Left"]="По левому краю", ["Right"]="По правому краю", ["Top"]="По верхнему краю",
        ["Bottom"]="По нижнему краю", ["CenterH"]="По центру (гориз.)", ["CenterV"]="По центру (верт.)",
        ["OpenFile"]="Открыть файл", ["ShowInExplorer"]="Показать в проводнике", ["CopyPath"]="Копировать путь",
        ["OpenTerminal"]="Открыть в терминале", ["Delete"]="Удалить",
        ["Save"]="Сохранить", ["Cancel"]="Отмена", ["Reset"]="Сбросить", ["Export"]="Экспорт", ["Import"]="Импорт",
        ["Font"]="Шрифт", ["Size"]="Размер", ["Color"]="Цвет", ["BgColor"]="Цвет фона", ["TextColor"]="Цвет текста",
        ["AccentColor"]="Цвет графика", ["ShowShadow"]="Показывать тень", ["Width"]="Ширина", ["Height"]="Высота",
        ["ShowTime"]="Показывать время", ["FormatTime"]="Формат (HH:mm)", ["ShowDate"]="Показывать дату",
        ["FormatDate"]="Формат (dd.MM.yy)", ["DayOfWeek"]="День недели", ["ShowCpu"]="Показывать ЦП", ["ShowRam"]="Показывать ОЗУ",
        ["NoteEditor"]="Редактор заметки", ["WidgetSettings"]="Настройки виджета", ["ZoneSettings"]="Настройки зоны",
        ["ZoneName"]="Название зоны", ["FontSize"]="Размер шрифта",
        ["General"]="Общие", ["Appearance"]="Внешний вид", ["Windows"]="Окна", ["Wallpaper"]="Обои",
        ["Hotkeys"]="Клавиши", ["Performance"]="Производительность", ["Behavior"]="Поведение", ["Theme"]="Тема",
        ["Language"]="Язык", ["AutoTheme"]="Авто-тема (по Windows)", ["DoubleClick"]="Двойной клик",
        ["AskExe"]="Спрашивать перед .exe", ["HideTray"]="Сворачивать в трей", ["StartTray"]="Старт в трее", ["AutoStart"]="Автозапуск с Windows",
        ["Display"]="Отображение", ["GridSize"]="Размер сетки", ["TitleHeight"]="Высота заголовка", ["TitleFont"]="Шрифт заголовка",
        ["Grid"]="Сетка", ["DotGrid"]="Точечная сетка", ["ShowHUD"]="Показывать HUD", ["ShowMinimap"]="Показывать миникарту", ["FileLabels"]="Подписи файлов",
        ["Colors"]="Цвета", ["BgColor2"]="Цвет фона", ["GridColor"]="Цвет сетки", ["AxisColor"]="Цвет осей",
        ["SnapGrid"]="Прилипание к сетке", ["SnapWin"]="Прилипание к окнам", ["SnapScreen"]="Прилипание к краям",
        ["SnapTol"]="Допуск (px)", ["WinW"]="Ширина окна", ["WinH"]="Высота окна", ["AnimSpeed"]="Скорость анимации",
        ["WallFolder"]="Папка с обоями", ["Slideshow"]="Слайдшоу", ["Interval"]="Интервал (сек)", ["Mode"]="Режим",
        ["HotkeysTitle"]="Ctrl / Shift / Alt + клавиша (F1–F12 без модификатора)", ["HotkeysCard"]="Горячие клавиши",
        ["MinimizeGlobal"]="Свернуть (глобально)", ["ZoomFit"]="Показать всё", ["NextBg"]="Следующий фон",
        ["ToggleGrid"]="Сетка", ["Refresh"]="Обновить", ["SaveLayout"]="Сохранить layout", ["SearchPalette"]="Палитра команд",
        ["Rendering"]="Рендеринг", ["GpuCache"]="Кэширующий GPU-рендер", ["Throttle"]="Троттлинг при перетаскивании", ["AutoSavePos"]="Автосохранение позиций",
        ["HiddenProcs"]="Скрытые процессы", ["Add"]="Добавить", ["Remove"]="Удалить", ["Search"]="Поиск...", ["Apply"]="Применить",
        ["DeleteZone"]="Удалить зону", ["DeleteNote"]="Удалить заметку", ["DeleteWidget"]="Удалить виджет",
        ["ConfirmRunExe"]="Запустить исполняемый файл?", ["Warning"]="Предупреждение", ["ErrorOpenFile"]="Не удалось открыть файл:",
        ["ResetSettings"]="Сбросить настройки? (Окна, заметки и файлы сохранятся)", ["Confirm"]="Подтверждение", ["ErrorFile"]="Ошибка файла",
        ["HotkeyConflict"]="Конфликт горячих клавиш! Назначьте разные клавиши.", ["Info"]="Информация", ["RestartRequired"]="Язык применится после перезапуска.",
        ["System"]="Системный монитор", ["Weather"]="Погода", ["Clock"]="Часы",
        ["WeatherInfo"]="Обновление каждые 15 минут.\nГород: Москва", ["TrayMinimized"]="Свернуто в трей.",
        ["EmptyDesktop"]="Рабочий стол пуст", ["DragFilesHint"]="Перетащите файлы сюда или щёлкните правой кнопкой",
        ["DrawMode"]="Рисование", ["Error"]="Ошибка", ["DoubleClickToEdit"]="Двойной клик для редактирования", ["PresentationSlide"]="Слайд",
        ["WeatherClear"]="Ясно", ["WeatherCloudy"]="Облачно", ["WeatherFog"]="Туман", ["WeatherRain"]="Дождь",
        ["WeatherSnow"]="Снег", ["WeatherThunder"]="Гроза", ["WeatherOvercast"]="Пасмурно", ["WeatherNoNetwork"]="Нет сети", ["WeatherLoading"]="Загрузка...",
        ["WindowsCount"]="Окон", ["DiscardChanges"]="Отменить несохранённые изменения?",
        ["ImageTooLarge"]="Изображение слишком большое (макс. 50 МБ, 8192×8192)", ["AddText"]="Текст", ["AddImage"]="Фото", ["PresentationEditor"]="Редактор заметки",
        ["Marketplace"]="Магазин модов", ["Install"]="Скачать и установить", ["Loading"]="Загрузка...",
        ["CompileError"]="Ошибка компиляции мода:", ["ModInstalled"]="Мод успешно установлен!",
        ["IndexFile"]="Файл индекса", ["ModsEmpty"]="Модов пока нет. Загрузите каталог или нажмите «Обновить».",
        ["IndexFilePh"]="https://.../index.json"
    };

    // ── English ────────────────────────────────────────────────
    private static Dictionary<string, string> En() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="Open", ["Exit"]="Exit",
        ["AddWidget"]="Add widget", ["AddNote"]="Add note", ["AddZone"]="Add zone",
        ["Settings"]="Settings...", ["Actions"]="Window actions", ["Pin"]="Pin on top", ["Unpin"]="Unpin",
        ["Maximize"]="Open", ["Minimize"]="Minimize", ["Close"]="Close",
        ["Align"]="Align", ["Left"]="Align left", ["Right"]="Align right", ["Top"]="Align top",
        ["Bottom"]="Align bottom", ["CenterH"]="Center horizontally", ["CenterV"]="Center vertically",
        ["OpenFile"]="Open file", ["ShowInExplorer"]="Show in Explorer", ["CopyPath"]="Copy path",
        ["OpenTerminal"]="Open in terminal", ["Delete"]="Delete",
        ["Save"]="Save", ["Cancel"]="Cancel", ["Reset"]="Reset", ["Export"]="Export", ["Import"]="Import",
        ["Font"]="Font", ["Size"]="Size", ["Color"]="Color", ["BgColor"]="Background", ["TextColor"]="Text color",
        ["AccentColor"]="Accent color", ["ShowShadow"]="Show shadow", ["Width"]="Width", ["Height"]="Height",
        ["ShowTime"]="Show time", ["FormatTime"]="Format (HH:mm)", ["ShowDate"]="Show date",
        ["FormatDate"]="Format (dd.MM.yy)", ["DayOfWeek"]="Day of week", ["ShowCpu"]="Show CPU", ["ShowRam"]="Show RAM",
        ["NoteEditor"]="Note editor", ["WidgetSettings"]="Widget settings", ["ZoneSettings"]="Zone settings",
        ["ZoneName"]="Zone name", ["FontSize"]="Font size",
        ["General"]="General", ["Appearance"]="Appearance", ["Windows"]="Windows", ["Wallpaper"]="Wallpaper",
        ["Hotkeys"]="Hotkeys", ["Performance"]="Performance", ["Behavior"]="Behavior", ["Theme"]="Theme",
        ["Language"]="Language", ["AutoTheme"]="Auto theme (Windows)", ["DoubleClick"]="Double click",
        ["AskExe"]="Ask before .exe", ["HideTray"]="Minimize to tray", ["StartTray"]="Start in tray", ["AutoStart"]="Start with Windows",
        ["Display"]="Display", ["GridSize"]="Grid size", ["TitleHeight"]="Title height", ["TitleFont"]="Title font size",
        ["Grid"]="Grid", ["DotGrid"]="Dot grid", ["ShowHUD"]="Show HUD", ["ShowMinimap"]="Show minimap", ["FileLabels"]="File labels",
        ["Colors"]="Colors", ["BgColor2"]="Background color", ["GridColor"]="Grid color", ["AxisColor"]="Axis color",
        ["SnapGrid"]="Snap to grid", ["SnapWin"]="Snap to windows", ["SnapScreen"]="Snap to edges",
        ["SnapTol"]="Tolerance (px)", ["WinW"]="Window width", ["WinH"]="Window height", ["AnimSpeed"]="Animation speed",
        ["WallFolder"]="Wallpaper folder", ["Slideshow"]="Slideshow", ["Interval"]="Interval (sec)", ["Mode"]="Mode",
        ["HotkeysTitle"]="Ctrl / Shift / Alt + key (F1–F12 without modifier)", ["HotkeysCard"]="Hotkeys",
        ["MinimizeGlobal"]="Minimize (global)", ["ZoomFit"]="Zoom to fit", ["NextBg"]="Next wallpaper",
        ["ToggleGrid"]="Toggle grid", ["Refresh"]="Refresh", ["SaveLayout"]="Save layout", ["SearchPalette"]="Command palette",
        ["Rendering"]="Rendering", ["GpuCache"]="Caching GPU renderer", ["Throttle"]="Throttle while dragging", ["AutoSavePos"]="Auto-save positions",
        ["HiddenProcs"]="Hidden processes", ["Add"]="Add", ["Remove"]="Remove", ["Search"]="Search...", ["Apply"]="Apply",
        ["DeleteZone"]="Delete zone", ["DeleteNote"]="Delete note", ["DeleteWidget"]="Delete widget",
        ["ConfirmRunExe"]="Run this executable?", ["Warning"]="Warning", ["ErrorOpenFile"]="Failed to open file:",
        ["ResetSettings"]="Reset settings? (Windows, notes and files are kept)", ["Confirm"]="Confirmation", ["ErrorFile"]="File error",
        ["HotkeyConflict"]="Hotkey conflict! Assign different keys.", ["Info"]="Information", ["RestartRequired"]="Language applies after restart.",
        ["System"]="System monitor", ["Weather"]="Weather", ["Clock"]="Clock",
        ["WeatherInfo"]="Updates every 15 minutes.\nCity: Moscow", ["TrayMinimized"]="Minimized to tray.",
        ["EmptyDesktop"]="Desktop is empty", ["DragFilesHint"]="Drag files here or right-click",
        ["DrawMode"]="Drawing", ["Error"]="Error", ["DoubleClickToEdit"]="Double-click to edit", ["PresentationSlide"]="Slide",
        ["WeatherClear"]="Clear", ["WeatherCloudy"]="Cloudy", ["WeatherFog"]="Fog", ["WeatherRain"]="Rain",
        ["WeatherSnow"]="Snow", ["WeatherThunder"]="Thunderstorm", ["WeatherOvercast"]="Overcast", ["WeatherNoNetwork"]="No network", ["WeatherLoading"]="Loading...",
        ["WindowsCount"]="Windows", ["DiscardChanges"]="Discard unsaved changes?",
        ["ImageTooLarge"]="Image too large (max 50 MB, 8192×8192)", ["AddText"]="Text", ["AddImage"]="Photo", ["PresentationEditor"]="Note editor",
        ["Marketplace"]="Mod marketplace", ["Install"]="Download & install", ["Loading"]="Loading...",
        ["CompileError"]="Mod compilation error:", ["ModInstalled"]="Mod installed!",
        ["IndexFile"]="Index file", ["ModsEmpty"]="No mods yet. Load a catalog or press Refresh.",
        ["IndexFilePh"]="https://.../index.json"
    };

    // ── Українська ─────────────────────────────────────────────
    private static Dictionary<string, string> Uk() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="Відкрити", ["Exit"]="Вихід",
        ["AddWidget"]="Додати віджет", ["AddNote"]="Додати нотатку", ["AddZone"]="Додати зону",
        ["Settings"]="Налаштування...", ["Actions"]="Дії з вікном", ["Pin"]="Закріпити поверх", ["Unpin"]="Відкріпити",
        ["Maximize"]="Відкрити", ["Minimize"]="Згорнути", ["Close"]="Закрити",
        ["Align"]="Вирівняти", ["Left"]="За лівим краєм", ["Right"]="За правим краєм", ["Top"]="За верхнім краєм",
        ["Bottom"]="За нижнім краєм", ["CenterH"]="По центру (гориз.)", ["CenterV"]="По центру (верт.)",
        ["OpenFile"]="Відкрити файл", ["ShowInExplorer"]="Показати в провіднику", ["CopyPath"]="Копіювати шлях",
        ["OpenTerminal"]="Відкрити в терміналі", ["Delete"]="Видалити",
        ["Save"]="Зберегти", ["Cancel"]="Скасувати", ["Reset"]="Скинути", ["Export"]="Експорт", ["Import"]="Імпорт",
        ["Font"]="Шрифт", ["Size"]="Розмір", ["Color"]="Колір", ["BgColor"]="Колір фону", ["TextColor"]="Колір тексту",
        ["AccentColor"]="Колір графіка", ["ShowShadow"]="Показувати тінь", ["Width"]="Ширина", ["Height"]="Висота",
        ["ShowTime"]="Показувати час", ["FormatTime"]="Формат (HH:mm)", ["ShowDate"]="Показувати дату",
        ["FormatDate"]="Формат (dd.MM.yy)", ["DayOfWeek"]="День тижня", ["ShowCpu"]="Показувати ЦП", ["ShowRam"]="Показувати ОЗП",
        ["NoteEditor"]="Редактор нотатки", ["WidgetSettings"]="Налаштування віджета", ["ZoneSettings"]="Налаштування зони",
        ["ZoneName"]="Назва зони", ["FontSize"]="Розмір шрифту",
        ["General"]="Загальні", ["Appearance"]="Вигляд", ["Windows"]="Вікна", ["Wallpaper"]="Шпалери",
        ["Hotkeys"]="Клавіші", ["Performance"]="Продуктивність", ["Behavior"]="Поведінка", ["Theme"]="Тема",
        ["Language"]="Мова", ["AutoTheme"]="Авто-тема (Windows)", ["DoubleClick"]="Подвійний клік",
        ["AskExe"]="Питати перед .exe", ["HideTray"]="Згортати в трей", ["StartTray"]="Старт у треї", ["AutoStart"]="Автозапуск з Windows",
        ["Display"]="Відображення", ["GridSize"]="Розмір сітки", ["TitleHeight"]="Висота заголовка", ["TitleFont"]="Шрифт заголовка",
        ["Grid"]="Сітка", ["DotGrid"]="Точкова сітка", ["ShowHUD"]="Показувати HUD", ["ShowMinimap"]="Показувати мінімапу", ["FileLabels"]="Підписи файлів",
        ["Colors"]="Кольори", ["BgColor2"]="Колір фону", ["GridColor"]="Колір сітки", ["AxisColor"]="Колір осей",
        ["SnapGrid"]="Прилипання до сітки", ["SnapWin"]="Прилипання до вікон", ["SnapScreen"]="Прилипання до країв",
        ["SnapTol"]="Допуск (px)", ["WinW"]="Ширина вікна", ["WinH"]="Висота вікна", ["AnimSpeed"]="Швидкість анімації",
        ["WallFolder"]="Тека шпалер", ["Slideshow"]="Слайдшоу", ["Interval"]="Інтервал (сек)", ["Mode"]="Режим",
        ["HotkeysTitle"]="Ctrl / Shift / Alt + клавіша (F1–F12 без модифікатора)", ["HotkeysCard"]="Гарячі клавіші",
        ["MinimizeGlobal"]="Згорнути (глобально)", ["ZoomFit"]="Показати все", ["NextBg"]="Наступний фон",
        ["ToggleGrid"]="Сітка", ["Refresh"]="Оновити", ["SaveLayout"]="Зберегти layout", ["SearchPalette"]="Палітра команд",
        ["Rendering"]="Рендеринг", ["GpuCache"]="Кешуючий GPU-рендер", ["Throttle"]="Тротлінг під час перетягування", ["AutoSavePos"]="Автозбереження позицій",
        ["HiddenProcs"]="Приховані процеси", ["Add"]="Додати", ["Remove"]="Видалити", ["Search"]="Пошук...", ["Apply"]="Застосувати",
        ["DeleteZone"]="Видалити зону", ["DeleteNote"]="Видалити нотатку", ["DeleteWidget"]="Видалити віджет",
        ["ConfirmRunExe"]="Запустити виконуваний файл?", ["Warning"]="Попередження", ["ErrorOpenFile"]="Не вдалося відкрити файл:",
        ["ResetSettings"]="Скинути налаштування? (Вікна, нотатки й файли збережуться)", ["Confirm"]="Підтвердження", ["ErrorFile"]="Помилка файлу",
        ["HotkeyConflict"]="Конфлікт гарячих клавіш! Призначте різні клавіші.", ["Info"]="Інформація", ["RestartRequired"]="Мова застосується після перезапуску.",
        ["System"]="Системний монітор", ["Weather"]="Погода", ["Clock"]="Годинник",
        ["WeatherInfo"]="Оновлення кожні 15 хвилин.\nМісто: Москва", ["TrayMinimized"]="Згорнуто в трей.",
        ["EmptyDesktop"]="Робочий стіл порожній", ["DragFilesHint"]="Перетягніть файли сюди або клацніть правою кнопкою",
        ["DrawMode"]="Малювання", ["Error"]="Помилка", ["DoubleClickToEdit"]="Подвійний клік для редагування", ["PresentationSlide"]="Слайд",
        ["WeatherClear"]="Ясно", ["WeatherCloudy"]="Хмарно", ["WeatherFog"]="Туман", ["WeatherRain"]="Дощ",
        ["WeatherSnow"]="Сніг", ["WeatherThunder"]="Гроза", ["WeatherOvercast"]="Похмуро", ["WeatherNoNetwork"]="Немає мережі", ["WeatherLoading"]="Завантаження...",
        ["WindowsCount"]="Вікон", ["DiscardChanges"]="Скасувати незбережені зміни?",
        ["ImageTooLarge"]="Зображення завелике (макс. 50 МБ, 8192×8192)", ["AddText"]="Текст", ["AddImage"]="Фото", ["PresentationEditor"]="Редактор нотатки",
        ["Marketplace"]="Магазин модів", ["Install"]="Завантажити й встановити", ["Loading"]="Завантаження...",
        ["CompileError"]="Помилка компіляції мода:", ["ModInstalled"]="Мод встановлено!"
    };

    // ── Polski ─────────────────────────────────────────────────
    private static Dictionary<string, string> Pl() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="Otwórz", ["Exit"]="Wyjście",
        ["AddWidget"]="Dodaj widżet", ["AddNote"]="Dodaj notatkę", ["AddZone"]="Dodaj strefę",
        ["Settings"]="Ustawienia...", ["Actions"]="Akcje okna", ["Pin"]="Przypnij na wierzchu", ["Unpin"]="Odepnij",
        ["Maximize"]="Otwórz", ["Minimize"]="Minimalizuj", ["Close"]="Zamknij",
        ["Align"]="Wyrównaj", ["Left"]="Do lewej", ["Right"]="Do prawej", ["Top"]="Do góry",
        ["Bottom"]="Do dołu", ["CenterH"]="Wyśrodkuj poziomo", ["CenterV"]="Wyśrodkuj pionowo",
        ["OpenFile"]="Otwórz plik", ["ShowInExplorer"]="Pokaż w Eksploratorze", ["CopyPath"]="Kopiuj ścieżkę",
        ["OpenTerminal"]="Otwórz w terminalu", ["Delete"]="Usuń",
        ["Save"]="Zapisz", ["Cancel"]="Anuluj", ["Reset"]="Resetuj", ["Export"]="Eksport", ["Import"]="Import",
        ["Font"]="Czcionka", ["Size"]="Rozmiar", ["Color"]="Kolor", ["BgColor"]="Kolor tła", ["TextColor"]="Kolor tekstu",
        ["AccentColor"]="Kolor akcentu", ["ShowShadow"]="Pokaż cień", ["Width"]="Szerokość", ["Height"]="Wysokość",
        ["ShowTime"]="Pokaż czas", ["FormatTime"]="Format (HH:mm)", ["ShowDate"]="Pokaż datę",
        ["FormatDate"]="Format (dd.MM.yy)", ["DayOfWeek"]="Dzień tygodnia", ["ShowCpu"]="Pokaż CPU", ["ShowRam"]="Pokaż RAM",
        ["NoteEditor"]="Edytor notatki", ["WidgetSettings"]="Ustawienia widżetu", ["ZoneSettings"]="Ustawienia strefy",
        ["ZoneName"]="Nazwa strefy", ["FontSize"]="Rozmiar czcionki",
        ["General"]="Ogólne", ["Appearance"]="Wygląd", ["Windows"]="Okna", ["Wallpaper"]="Tapeta",
        ["Hotkeys"]="Skróty", ["Performance"]="Wydajność", ["Behavior"]="Zachowanie", ["Theme"]="Motyw",
        ["Language"]="Język", ["AutoTheme"]="Automatyczny motyw", ["DoubleClick"]="Dwuklik",
        ["AskExe"]="Pytaj przed .exe", ["HideTray"]="Minimalizuj do zasobnika", ["StartTray"]="Start w zasobniku", ["AutoStart"]="Autostart z Windows",
        ["Display"]="Wyświetlanie", ["GridSize"]="Rozmiar siatki", ["TitleHeight"]="Wysokość paska", ["TitleFont"]="Czcionka paska",
        ["Grid"]="Siatka", ["DotGrid"]="Siatka kropkowa", ["ShowHUD"]="Pokaż HUD", ["ShowMinimap"]="Pokaż minimapę", ["FileLabels"]="Etykiety plików",
        ["Colors"]="Kolory", ["BgColor2"]="Kolor tła", ["GridColor"]="Kolor siatki", ["AxisColor"]="Kolor osi",
        ["SnapGrid"]="Przyciągaj do siatki", ["SnapWin"]="Przyciągaj do okien", ["SnapScreen"]="Przyciągaj do krawędzi",
        ["SnapTol"]="Tolerancja (px)", ["WinW"]="Szerokość okna", ["WinH"]="Wysokość okna", ["AnimSpeed"]="Prędkość animacji",
        ["WallFolder"]="Folder tapet", ["Slideshow"]="Pokaz slajdów", ["Interval"]="Interwał (s)", ["Mode"]="Tryb",
        ["HotkeysTitle"]="Ctrl / Shift / Alt + klawisz (F1–F12 bez modyfikatora)", ["HotkeysCard"]="Skróty klawiszowe",
        ["MinimizeGlobal"]="Minimalizuj (globalnie)", ["ZoomFit"]="Dopasuj widok", ["NextBg"]="Następna tapeta",
        ["ToggleGrid"]="Siatka", ["Refresh"]="Odśwież", ["SaveLayout"]="Zapisz układ", ["SearchPalette"]="Paleta poleceń",
        ["Rendering"]="Renderowanie", ["GpuCache"]="Renderer GPU z pamięcią podręczną", ["Throttle"]="Ograniczaj podczas przeciągania", ["AutoSavePos"]="Autozapis pozycji",
        ["HiddenProcs"]="Ukryte procesy", ["Add"]="Dodaj", ["Remove"]="Usuń", ["Search"]="Szukaj...", ["Apply"]="Zastosuj",
        ["DeleteZone"]="Usuń strefę", ["DeleteNote"]="Usuń notatkę", ["DeleteWidget"]="Usuń widżet",
        ["ConfirmRunExe"]="Uruchomić ten plik wykonywalny?", ["Warning"]="Ostrzeżenie", ["ErrorOpenFile"]="Nie udało się otworzyć pliku:",
        ["ResetSettings"]="Zresetować ustawienia? (Okna, notatki i pliki zostaną)", ["Confirm"]="Potwierdzenie", ["ErrorFile"]="Błąd pliku",
        ["HotkeyConflict"]="Konflikt skrótów! Przypisz różne klawisze.", ["Info"]="Informacja", ["RestartRequired"]="Język zostanie zastosowany po restarcie.",
        ["System"]="Monitor systemu", ["Weather"]="Pogoda", ["Clock"]="Zegar",
        ["WeatherInfo"]="Aktualizacja co 15 minut.\nMiasto: Moskwa", ["TrayMinimized"]="Zminimalizowano do zasobnika.",
        ["EmptyDesktop"]="Pulpit jest pusty", ["DragFilesHint"]="Przeciągnij pliki tutaj lub kliknij prawym przyciskiem",
        ["DrawMode"]="Rysowanie", ["Error"]="Błąd", ["DoubleClickToEdit"]="Dwuklik, aby edytować", ["PresentationSlide"]="Slajd",
        ["WeatherClear"]="Bezchmurnie", ["WeatherCloudy"]="Pochmurno", ["WeatherFog"]="Mgła", ["WeatherRain"]="Deszcz",
        ["WeatherSnow"]="Śnieg", ["WeatherThunder"]="Burza", ["WeatherOvercast"]="Zachmurzenie", ["WeatherNoNetwork"]="Brak sieci", ["WeatherLoading"]="Ładowanie...",
        ["WindowsCount"]="Okna", ["DiscardChanges"]="Odrzucić niezapisane zmiany?",
        ["ImageTooLarge"]="Obraz za duży (maks. 50 MB, 8192×8192)", ["AddText"]="Tekst", ["AddImage"]="Zdjęcie", ["PresentationEditor"]="Edytor notatki",
        ["Marketplace"]="Sklep z modami", ["Install"]="Pobierz i zainstaluj", ["Loading"]="Ładowanie...",
        ["CompileError"]="Błąd kompilacji moda:", ["ModInstalled"]="Mod zainstalowany!"
    };

    // ── Deutsch ────────────────────────────────────────────────
    private static Dictionary<string, string> De() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="Öffnen", ["Exit"]="Beenden",
        ["AddWidget"]="Widget hinzufügen", ["AddNote"]="Notiz hinzufügen", ["AddZone"]="Zone hinzufügen",
        ["Settings"]="Einstellungen...", ["Actions"]="Fensteraktionen", ["Pin"]="Immer im Vordergrund", ["Unpin"]="Lösen",
        ["Maximize"]="Öffnen", ["Minimize"]="Minimieren", ["Close"]="Schließen",
        ["Align"]="Ausrichten", ["Left"]="Links", ["Right"]="Rechts", ["Top"]="Oben",
        ["Bottom"]="Unten", ["CenterH"]="Horizontal zentrieren", ["CenterV"]="Vertikal zentrieren",
        ["OpenFile"]="Datei öffnen", ["ShowInExplorer"]="Im Explorer anzeigen", ["CopyPath"]="Pfad kopieren",
        ["OpenTerminal"]="Im Terminal öffnen", ["Delete"]="Löschen",
        ["Save"]="Speichern", ["Cancel"]="Abbrechen", ["Reset"]="Zurücksetzen", ["Export"]="Export", ["Import"]="Import",
        ["Font"]="Schriftart", ["Size"]="Größe", ["Color"]="Farbe", ["BgColor"]="Hintergrund", ["TextColor"]="Textfarbe",
        ["AccentColor"]="Akzentfarbe", ["ShowShadow"]="Schatten anzeigen", ["Width"]="Breite", ["Height"]="Höhe",
        ["ShowTime"]="Zeit anzeigen", ["FormatTime"]="Format (HH:mm)", ["ShowDate"]="Datum anzeigen",
        ["FormatDate"]="Format (TT.MM.JJ)", ["DayOfWeek"]="Wochentag", ["ShowCpu"]="CPU anzeigen", ["ShowRam"]="RAM anzeigen",
        ["NoteEditor"]="Notiz-Editor", ["WidgetSettings"]="Widget-Einstellungen", ["ZoneSettings"]="Zonen-Einstellungen",
        ["ZoneName"]="Zonenname", ["FontSize"]="Schriftgröße",
        ["General"]="Allgemein", ["Appearance"]="Darstellung", ["Windows"]="Fenster", ["Wallpaper"]="Hintergrundbild",
        ["Hotkeys"]="Tastenkürzel", ["Performance"]="Leistung", ["Behavior"]="Verhalten", ["Theme"]="Design",
        ["Language"]="Sprache", ["AutoTheme"]="Design automatisch (Windows)", ["DoubleClick"]="Doppelklick",
        ["AskExe"]="Vor .exe fragen", ["HideTray"]="In Tray minimieren", ["StartTray"]="Im Tray starten", ["AutoStart"]="Mit Windows starten",
        ["Display"]="Anzeige", ["GridSize"]="Rastergröße", ["TitleHeight"]="Titelhöhe", ["TitleFont"]="Titelschriftgröße",
        ["Grid"]="Raster", ["DotGrid"]="Punktraster", ["ShowHUD"]="HUD anzeigen", ["ShowMinimap"]="Minimap anzeigen", ["FileLabels"]="Dateibeschriftungen",
        ["Colors"]="Farben", ["BgColor2"]="Hintergrundfarbe", ["GridColor"]="Rasterfarbe", ["AxisColor"]="Achsenfarbe",
        ["SnapGrid"]="Am Raster einrasten", ["SnapWin"]="An Fenstern einrasten", ["SnapScreen"]="An Kanten einrasten",
        ["SnapTol"]="Toleranz (px)", ["WinW"]="Fensterbreite", ["WinH"]="Fensterhöhe", ["AnimSpeed"]="Animationsgeschwindigkeit",
        ["WallFolder"]="Hintergrund-Ordner", ["Slideshow"]="Diashow", ["Interval"]="Intervall (s)", ["Mode"]="Modus",
        ["HotkeysTitle"]="Strg / Shift / Alt + Taste (F1–F12 ohne Modifikator)", ["HotkeysCard"]="Tastenkürzel",
        ["MinimizeGlobal"]="Minimieren (global)", ["ZoomFit"]="Alles anzeigen", ["NextBg"]="Nächstes Bild",
        ["ToggleGrid"]="Raster", ["Refresh"]="Aktualisieren", ["SaveLayout"]="Layout speichern", ["SearchPalette"]="Befehlspalette",
        ["Rendering"]="Rendering", ["GpuCache"]="GPU-Renderer mit Cache", ["Throttle"]="Beim Ziehen drosseln", ["AutoSavePos"]="Positionen automatisch speichern",
        ["HiddenProcs"]="Ausgeblendete Prozesse", ["Add"]="Hinzufügen", ["Remove"]="Entfernen", ["Search"]="Suchen...", ["Apply"]="Anwenden",
        ["DeleteZone"]="Zone löschen", ["DeleteNote"]="Notiz löschen", ["DeleteWidget"]="Widget löschen",
        ["ConfirmRunExe"]="Diese ausführbare Datei starten?", ["Warning"]="Warnung", ["ErrorOpenFile"]="Datei konnte nicht geöffnet werden:",
        ["ResetSettings"]="Einstellungen zurücksetzen? (Fenster, Notizen und Dateien bleiben)", ["Confirm"]="Bestätigung", ["ErrorFile"]="Dateifehler",
        ["HotkeyConflict"]="Tastenkürzel-Konflikt! Verschiedene Tasten zuweisen.", ["Info"]="Information", ["RestartRequired"]="Sprache wird nach Neustart angewendet.",
        ["System"]="Systemmonitor", ["Weather"]="Wetter", ["Clock"]="Uhr",
        ["WeatherInfo"]="Aktualisierung alle 15 Minuten.\nStadt: Moskau", ["TrayMinimized"]="In Tray minimiert.",
        ["EmptyDesktop"]="Desktop ist leer", ["DragFilesHint"]="Dateien hierher ziehen oder Rechtsklick",
        ["DrawMode"]="Zeichnen", ["Error"]="Fehler", ["DoubleClickToEdit"]="Doppelklick zum Bearbeiten", ["PresentationSlide"]="Folie",
        ["WeatherClear"]="Klar", ["WeatherCloudy"]="Bewölkt", ["WeatherFog"]="Nebel", ["WeatherRain"]="Regen",
        ["WeatherSnow"]="Schnee", ["WeatherThunder"]="Gewitter", ["WeatherOvercast"]="Bedeckt", ["WeatherNoNetwork"]="Kein Netzwerk", ["WeatherLoading"]="Lädt...",
        ["WindowsCount"]="Fenster", ["DiscardChanges"]="Ungespeicherte Änderungen verwerfen?",
        ["ImageTooLarge"]="Bild zu groß (max. 50 MB, 8192×8192)", ["AddText"]="Text", ["AddImage"]="Foto", ["PresentationEditor"]="Notiz-Editor",
        ["Marketplace"]="Mod-Marktplatz", ["Install"]="Herunterladen & installieren", ["Loading"]="Lädt...",
        ["CompileError"]="Mod-Kompilierungsfehler:", ["ModInstalled"]="Mod installiert!"
    };

    // ── Español ────────────────────────────────────────────────
    private static Dictionary<string, string> Es() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="Abrir", ["Exit"]="Salir",
        ["AddWidget"]="Añadir widget", ["AddNote"]="Añadir nota", ["AddZone"]="Añadir zona",
        ["Settings"]="Ajustes...", ["Actions"]="Acciones de ventana", ["Pin"]="Fijar encima", ["Unpin"]="Soltar",
        ["Maximize"]="Abrir", ["Minimize"]="Minimizar", ["Close"]="Cerrar",
        ["Align"]="Alinear", ["Left"]="A la izquierda", ["Right"]="A la derecha", ["Top"]="Arriba",
        ["Bottom"]="Abajo", ["CenterH"]="Centrar horizontal", ["CenterV"]="Centrar vertical",
        ["OpenFile"]="Abrir archivo", ["ShowInExplorer"]="Mostrar en el Explorador", ["CopyPath"]="Copiar ruta",
        ["OpenTerminal"]="Abrir en terminal", ["Delete"]="Eliminar",
        ["Save"]="Guardar", ["Cancel"]="Cancelar", ["Reset"]="Restablecer", ["Export"]="Exportar", ["Import"]="Importar",
        ["Font"]="Fuente", ["Size"]="Tamaño", ["Color"]="Color", ["BgColor"]="Fondo", ["TextColor"]="Color del texto",
        ["AccentColor"]="Color de acento", ["ShowShadow"]="Mostrar sombra", ["Width"]="Ancho", ["Height"]="Alto",
        ["ShowTime"]="Mostrar hora", ["FormatTime"]="Formato (HH:mm)", ["ShowDate"]="Mostrar fecha",
        ["FormatDate"]="Formato (dd.MM.yy)", ["DayOfWeek"]="Día de la semana", ["ShowCpu"]="Mostrar CPU", ["ShowRam"]="Mostrar RAM",
        ["NoteEditor"]="Editor de notas", ["WidgetSettings"]="Ajustes del widget", ["ZoneSettings"]="Ajustes de zona",
        ["ZoneName"]="Nombre de zona", ["FontSize"]="Tamaño de fuente",
        ["General"]="General", ["Appearance"]="Apariencia", ["Windows"]="Ventanas", ["Wallpaper"]="Fondo",
        ["Hotkeys"]="Atajos", ["Performance"]="Rendimiento", ["Behavior"]="Comportamiento", ["Theme"]="Tema",
        ["Language"]="Idioma", ["AutoTheme"]="Tema automático (Windows)", ["DoubleClick"]="Doble clic",
        ["AskExe"]="Preguntar antes de .exe", ["HideTray"]="Minimizar a la bandeja", ["StartTray"]="Iniciar en bandeja", ["AutoStart"]="Iniciar con Windows",
        ["Display"]="Visualización", ["GridSize"]="Tamaño de cuadrícula", ["TitleHeight"]="Alto del título", ["TitleFont"]="Fuente del título",
        ["Grid"]="Cuadrícula", ["DotGrid"]="Cuadrícula de puntos", ["ShowHUD"]="Mostrar HUD", ["ShowMinimap"]="Mostrar minimapa", ["FileLabels"]="Etiquetas de archivos",
        ["Colors"]="Colores", ["BgColor2"]="Color de fondo", ["GridColor"]="Color de cuadrícula", ["AxisColor"]="Color de ejes",
        ["SnapGrid"]="Ajustar a cuadrícula", ["SnapWin"]="Ajustar a ventanas", ["SnapScreen"]="Ajustar a bordes",
        ["SnapTol"]="Tolerancia (px)", ["WinW"]="Ancho de ventana", ["WinH"]="Alto de ventana", ["AnimSpeed"]="Velocidad de animación",
        ["WallFolder"]="Carpeta de fondos", ["Slideshow"]="Presentación", ["Interval"]="Intervalo (s)", ["Mode"]="Modo",
        ["HotkeysTitle"]="Ctrl / Shift / Alt + tecla (F1–F12 sin modificador)", ["HotkeysCard"]="Atajos de teclado",
        ["MinimizeGlobal"]="Minimizar (global)", ["ZoomFit"]="Ver todo", ["NextBg"]="Siguiente fondo",
        ["ToggleGrid"]="Cuadrícula", ["Refresh"]="Actualizar", ["SaveLayout"]="Guardar diseño", ["SearchPalette"]="Paleta de comandos",
        ["Rendering"]="Renderizado", ["GpuCache"]="Renderizador GPU con caché", ["Throttle"]="Limitar al arrastrar", ["AutoSavePos"]="Autoguardar posiciones",
        ["HiddenProcs"]="Procesos ocultos", ["Add"]="Añadir", ["Remove"]="Quitar", ["Search"]="Buscar...", ["Apply"]="Aplicar",
        ["DeleteZone"]="Eliminar zona", ["DeleteNote"]="Eliminar nota", ["DeleteWidget"]="Eliminar widget",
        ["ConfirmRunExe"]="¿Ejecutar este archivo?", ["Warning"]="Advertencia", ["ErrorOpenFile"]="No se pudo abrir el archivo:",
        ["ResetSettings"]="¿Restablecer ajustes? (Ventanas, notas y archivos se conservan)", ["Confirm"]="Confirmación", ["ErrorFile"]="Error de archivo",
        ["HotkeyConflict"]="¡Conflicto de atajos! Asigna teclas distintas.", ["Info"]="Información", ["RestartRequired"]="El idioma se aplica al reiniciar.",
        ["System"]="Monitor del sistema", ["Weather"]="Clima", ["Clock"]="Reloj",
        ["WeatherInfo"]="Actualiza cada 15 minutos.\nCiudad: Moscú", ["TrayMinimized"]="Minimizado a la bandeja.",
        ["EmptyDesktop"]="El escritorio está vacío", ["DragFilesHint"]="Arrastra archivos aquí o haz clic derecho",
        ["DrawMode"]="Dibujo", ["Error"]="Error", ["DoubleClickToEdit"]="Doble clic para editar", ["PresentationSlide"]="Diapositiva",
        ["WeatherClear"]="Despejado", ["WeatherCloudy"]="Nublado", ["WeatherFog"]="Niebla", ["WeatherRain"]="Lluvia",
        ["WeatherSnow"]="Nieve", ["WeatherThunder"]="Tormenta", ["WeatherOvercast"]="Cubierto", ["WeatherNoNetwork"]="Sin red", ["WeatherLoading"]="Cargando...",
        ["WindowsCount"]="Ventanas", ["DiscardChanges"]="¿Descartar cambios sin guardar?",
        ["ImageTooLarge"]="Imagen demasiado grande (máx. 50 MB, 8192×8192)", ["AddText"]="Texto", ["AddImage"]="Foto", ["PresentationEditor"]="Editor de notas",
        ["Marketplace"]="Tienda de mods", ["Install"]="Descargar e instalar", ["Loading"]="Cargando...",
        ["CompileError"]="Error de compilación del mod:", ["ModInstalled"]="¡Mod instalado!"
    };

    // ── Français ───────────────────────────────────────────────
    private static Dictionary<string, string> Fr() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="Ouvrir", ["Exit"]="Quitter",
        ["AddWidget"]="Ajouter un widget", ["AddNote"]="Ajouter une note", ["AddZone"]="Ajouter une zone",
        ["Settings"]="Paramètres...", ["Actions"]="Actions de fenêtre", ["Pin"]="Épingler au premier plan", ["Unpin"]="Détacher",
        ["Maximize"]="Ouvrir", ["Minimize"]="Réduire", ["Close"]="Fermer",
        ["Align"]="Aligner", ["Left"]="À gauche", ["Right"]="À droite", ["Top"]="En haut",
        ["Bottom"]="En bas", ["CenterH"]="Centrer horizontalement", ["CenterV"]="Centrer verticalement",
        ["OpenFile"]="Ouvrir le fichier", ["ShowInExplorer"]="Afficher dans l'Explorateur", ["CopyPath"]="Copier le chemin",
        ["OpenTerminal"]="Ouvrir dans le terminal", ["Delete"]="Supprimer",
        ["Save"]="Enregistrer", ["Cancel"]="Annuler", ["Reset"]="Réinitialiser", ["Export"]="Exporter", ["Import"]="Importer",
        ["Font"]="Police", ["Size"]="Taille", ["Color"]="Couleur", ["BgColor"]="Arrière-plan", ["TextColor"]="Couleur du texte",
        ["AccentColor"]="Couleur d'accent", ["ShowShadow"]="Afficher l'ombre", ["Width"]="Largeur", ["Height"]="Hauteur",
        ["ShowTime"]="Afficher l'heure", ["FormatTime"]="Format (HH:mm)", ["ShowDate"]="Afficher la date",
        ["FormatDate"]="Format (jj.MM.aa)", ["DayOfWeek"]="Jour de la semaine", ["ShowCpu"]="Afficher CPU", ["ShowRam"]="Afficher RAM",
        ["NoteEditor"]="Éditeur de note", ["WidgetSettings"]="Paramètres du widget", ["ZoneSettings"]="Paramètres de zone",
        ["ZoneName"]="Nom de la zone", ["FontSize"]="Taille de police",
        ["General"]="Général", ["Appearance"]="Apparence", ["Windows"]="Fenêtres", ["Wallpaper"]="Fond d'écran",
        ["Hotkeys"]="Raccourcis", ["Performance"]="Performance", ["Behavior"]="Comportement", ["Theme"]="Thème",
        ["Language"]="Langue", ["AutoTheme"]="Thème auto (Windows)", ["DoubleClick"]="Double-clic",
        ["AskExe"]="Demander avant .exe", ["HideTray"]="Réduire dans la zone", ["StartTray"]="Démarrer dans la zone", ["AutoStart"]="Démarrer avec Windows",
        ["Display"]="Affichage", ["GridSize"]="Taille de grille", ["TitleHeight"]="Hauteur du titre", ["TitleFont"]="Police du titre",
        ["Grid"]="Grille", ["DotGrid"]="Grille pointillée", ["ShowHUD"]="Afficher le HUD", ["ShowMinimap"]="Afficher la mini-carte", ["FileLabels"]="Étiquettes de fichiers",
        ["Colors"]="Couleurs", ["BgColor2"]="Couleur de fond", ["GridColor"]="Couleur de grille", ["AxisColor"]="Couleur des axes",
        ["SnapGrid"]="Aimanter à la grille", ["SnapWin"]="Aimanter aux fenêtres", ["SnapScreen"]="Aimanter aux bords",
        ["SnapTol"]="Tolérance (px)", ["WinW"]="Largeur de fenêtre", ["WinH"]="Hauteur de fenêtre", ["AnimSpeed"]="Vitesse d'animation",
        ["WallFolder"]="Dossier de fonds", ["Slideshow"]="Diaporama", ["Interval"]="Intervalle (s)", ["Mode"]="Mode",
        ["HotkeysTitle"]="Ctrl / Maj / Alt + touche (F1–F12 sans modificateur)", ["HotkeysCard"]="Raccourcis clavier",
        ["MinimizeGlobal"]="Réduire (global)", ["ZoomFit"]="Tout afficher", ["NextBg"]="Fond suivant",
        ["ToggleGrid"]="Grille", ["Refresh"]="Actualiser", ["SaveLayout"]="Enregistrer la disposition", ["SearchPalette"]="Palette de commandes",
        ["Rendering"]="Rendu", ["GpuCache"]="Rendu GPU avec cache", ["Throttle"]="Limiter pendant le glissement", ["AutoSavePos"]="Sauvegarde auto des positions",
        ["HiddenProcs"]="Processus masqués", ["Add"]="Ajouter", ["Remove"]="Retirer", ["Search"]="Rechercher...", ["Apply"]="Appliquer",
        ["DeleteZone"]="Supprimer la zone", ["DeleteNote"]="Supprimer la note", ["DeleteWidget"]="Supprimer le widget",
        ["ConfirmRunExe"]="Exécuter ce fichier ?", ["Warning"]="Avertissement", ["ErrorOpenFile"]="Impossible d'ouvrir le fichier :",
        ["ResetSettings"]="Réinitialiser ? (Fenêtres, notes et fichiers conservés)", ["Confirm"]="Confirmation", ["ErrorFile"]="Erreur de fichier",
        ["HotkeyConflict"]="Conflit de raccourcis ! Assignez des touches différentes.", ["Info"]="Information", ["RestartRequired"]="La langue s'applique au redémarrage.",
        ["System"]="Moniteur système", ["Weather"]="Météo", ["Clock"]="Horloge",
        ["WeatherInfo"]="Mise à jour toutes les 15 minutes.\nVille : Moscou", ["TrayMinimized"]="Réduit dans la zone.",
        ["EmptyDesktop"]="Le bureau est vide", ["DragFilesHint"]="Glissez des fichiers ici ou clic droit",
        ["DrawMode"]="Dessin", ["Error"]="Erreur", ["DoubleClickToEdit"]="Double-clic pour éditer", ["PresentationSlide"]="Diapositive",
        ["WeatherClear"]="Dégagé", ["WeatherCloudy"]="Nuageux", ["WeatherFog"]="Brouillard", ["WeatherRain"]="Pluie",
        ["WeatherSnow"]="Neige", ["WeatherThunder"]="Orage", ["WeatherOvercast"]="Couvert", ["WeatherNoNetwork"]="Pas de réseau", ["WeatherLoading"]="Chargement...",
        ["WindowsCount"]="Fenêtres", ["DiscardChanges"]="Abandonner les modifications ?",
        ["ImageTooLarge"]="Image trop grande (max 50 Mo, 8192×8192)", ["AddText"]="Texte", ["AddImage"]="Photo", ["PresentationEditor"]="Éditeur de note",
        ["Marketplace"]="Boutique de mods", ["Install"]="Télécharger et installer", ["Loading"]="Chargement...",
        ["CompileError"]="Erreur de compilation du mod :", ["ModInstalled"]="Mod installé !"
    };

    // ── Italiano ───────────────────────────────────────────────
    private static Dictionary<string, string> It() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="Apri", ["Exit"]="Esci",
        ["AddWidget"]="Aggiungi widget", ["AddNote"]="Aggiungi nota", ["AddZone"]="Aggiungi zona",
        ["Settings"]="Impostazioni...", ["Actions"]="Azioni finestra", ["Pin"]="Fissa in primo piano", ["Unpin"]="Sgancia",
        ["Maximize"]="Apri", ["Minimize"]="Riduci", ["Close"]="Chiudi",
        ["Align"]="Allinea", ["Left"]="A sinistra", ["Right"]="A destra", ["Top"]="In alto",
        ["Bottom"]="In basso", ["CenterH"]="Centra orizzontale", ["CenterV"]="Centra verticale",
        ["OpenFile"]="Apri file", ["ShowInExplorer"]="Mostra in Esplora risorse", ["CopyPath"]="Copia percorso",
        ["OpenTerminal"]="Apri nel terminale", ["Delete"]="Elimina",
        ["Save"]="Salva", ["Cancel"]="Annulla", ["Reset"]="Ripristina", ["Export"]="Esporta", ["Import"]="Importa",
        ["Font"]="Carattere", ["Size"]="Dimensione", ["Color"]="Colore", ["BgColor"]="Sfondo", ["TextColor"]="Colore testo",
        ["AccentColor"]="Colore accento", ["ShowShadow"]="Mostra ombra", ["Width"]="Larghezza", ["Height"]="Altezza",
        ["ShowTime"]="Mostra ora", ["FormatTime"]="Formato (HH:mm)", ["ShowDate"]="Mostra data",
        ["FormatDate"]="Formato (gg.MM.aa)", ["DayOfWeek"]="Giorno della settimana", ["ShowCpu"]="Mostra CPU", ["ShowRam"]="Mostra RAM",
        ["NoteEditor"]="Editor nota", ["WidgetSettings"]="Impostazioni widget", ["ZoneSettings"]="Impostazioni zona",
        ["ZoneName"]="Nome zona", ["FontSize"]="Dimensione carattere",
        ["General"]="Generale", ["Appearance"]="Aspetto", ["Windows"]="Finestre", ["Wallpaper"]="Sfondo",
        ["Hotkeys"]="Scorciatoie", ["Performance"]="Prestazioni", ["Behavior"]="Comportamento", ["Theme"]="Tema",
        ["Language"]="Lingua", ["AutoTheme"]="Tema automatico (Windows)", ["DoubleClick"]="Doppio clic",
        ["AskExe"]="Chiedi prima di .exe", ["HideTray"]="Riduci nel vassoio", ["StartTray"]="Avvia nel vassoio", ["AutoStart"]="Avvia con Windows",
        ["Display"]="Visualizzazione", ["GridSize"]="Dimensione griglia", ["TitleHeight"]="Altezza titolo", ["TitleFont"]="Carattere titolo",
        ["Grid"]="Griglia", ["DotGrid"]="Griglia a punti", ["ShowHUD"]="Mostra HUD", ["ShowMinimap"]="Mostra minimappa", ["FileLabels"]="Etichette file",
        ["Colors"]="Colori", ["BgColor2"]="Colore sfondo", ["GridColor"]="Colore griglia", ["AxisColor"]="Colore assi",
        ["SnapGrid"]="Aggancia alla griglia", ["SnapWin"]="Aggancia alle finestre", ["SnapScreen"]="Aggancia ai bordi",
        ["SnapTol"]="Tolleranza (px)", ["WinW"]="Larghezza finestra", ["WinH"]="Altezza finestra", ["AnimSpeed"]="Velocità animazione",
        ["WallFolder"]="Cartella sfondi", ["Slideshow"]="Presentazione", ["Interval"]="Intervallo (s)", ["Mode"]="Modalità",
        ["HotkeysTitle"]="Ctrl / Shift / Alt + tasto (F1–F12 senza modificatore)", ["HotkeysCard"]="Scorciatoie",
        ["MinimizeGlobal"]="Riduci (globale)", ["ZoomFit"]="Mostra tutto", ["NextBg"]="Sfondo successivo",
        ["ToggleGrid"]="Griglia", ["Refresh"]="Aggiorna", ["SaveLayout"]="Salva layout", ["SearchPalette"]="Palette comandi",
        ["Rendering"]="Rendering", ["GpuCache"]="Renderer GPU con cache", ["Throttle"]="Limita durante il trascinamento", ["AutoSavePos"]="Salvataggio automatico posizioni",
        ["HiddenProcs"]="Processi nascosti", ["Add"]="Aggiungi", ["Remove"]="Rimuovi", ["Search"]="Cerca...", ["Apply"]="Applica",
        ["DeleteZone"]="Elimina zona", ["DeleteNote"]="Elimina nota", ["DeleteWidget"]="Elimina widget",
        ["ConfirmRunExe"]="Eseguire questo file?", ["Warning"]="Avviso", ["ErrorOpenFile"]="Impossibile aprire il file:",
        ["ResetSettings"]="Ripristinare? (Finestre, note e file vengono mantenuti)", ["Confirm"]="Conferma", ["ErrorFile"]="Errore file",
        ["HotkeyConflict"]="Conflitto scorciatoie! Assegna tasti diversi.", ["Info"]="Informazione", ["RestartRequired"]="La lingua si applica al riavvio.",
        ["System"]="Monitor di sistema", ["Weather"]="Meteo", ["Clock"]="Orologio",
        ["WeatherInfo"]="Aggiornamento ogni 15 minuti.\nCittà: Mosca", ["TrayMinimized"]="Ridotto nel vassoio.",
        ["EmptyDesktop"]="Il desktop è vuoto", ["DragFilesHint"]="Trascina i file qui o clic destro",
        ["DrawMode"]="Disegno", ["Error"]="Errore", ["DoubleClickToEdit"]="Doppio clic per modificare", ["PresentationSlide"]="Diapositiva",
        ["WeatherClear"]="Sereno", ["WeatherCloudy"]="Nuvoloso", ["WeatherFog"]="Nebbia", ["WeatherRain"]="Pioggia",
        ["WeatherSnow"]="Neve", ["WeatherThunder"]="Temporale", ["WeatherOvercast"]="Coperto", ["WeatherNoNetwork"]="Nessuna rete", ["WeatherLoading"]="Caricamento...",
        ["WindowsCount"]="Finestre", ["DiscardChanges"]="Scartare le modifiche non salvate?",
        ["ImageTooLarge"]="Immagine troppo grande (max 50 MB, 8192×8192)", ["AddText"]="Testo", ["AddImage"]="Foto", ["PresentationEditor"]="Editor nota",
        ["Marketplace"]="Negozio mod", ["Install"]="Scarica e installa", ["Loading"]="Caricamento...",
        ["CompileError"]="Errore compilazione mod:", ["ModInstalled"]="Mod installato!"
    };

    // ── Português ──────────────────────────────────────────────
    private static Dictionary<string, string> Pt() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="Abrir", ["Exit"]="Sair",
        ["AddWidget"]="Adicionar widget", ["AddNote"]="Adicionar nota", ["AddZone"]="Adicionar zona",
        ["Settings"]="Configurações...", ["Actions"]="Ações da janela", ["Pin"]="Fixar no topo", ["Unpin"]="Desafixar",
        ["Maximize"]="Abrir", ["Minimize"]="Minimizar", ["Close"]="Fechar",
        ["Align"]="Alinhar", ["Left"]="À esquerda", ["Right"]="À direita", ["Top"]="Em cima",
        ["Bottom"]="Embaixo", ["CenterH"]="Centralizar horizontal", ["CenterV"]="Centralizar vertical",
        ["OpenFile"]="Abrir arquivo", ["ShowInExplorer"]="Mostrar no Explorer", ["CopyPath"]="Copiar caminho",
        ["OpenTerminal"]="Abrir no terminal", ["Delete"]="Excluir",
        ["Save"]="Salvar", ["Cancel"]="Cancelar", ["Reset"]="Redefinir", ["Export"]="Exportar", ["Import"]="Importar",
        ["Font"]="Fonte", ["Size"]="Tamanho", ["Color"]="Cor", ["BgColor"]="Fundo", ["TextColor"]="Cor do texto",
        ["AccentColor"]="Cor de destaque", ["ShowShadow"]="Mostrar sombra", ["Width"]="Largura", ["Height"]="Altura",
        ["ShowTime"]="Mostrar hora", ["FormatTime"]="Formato (HH:mm)", ["ShowDate"]="Mostrar data",
        ["FormatDate"]="Formato (dd.MM.aa)", ["DayOfWeek"]="Dia da semana", ["ShowCpu"]="Mostrar CPU", ["ShowRam"]="Mostrar RAM",
        ["NoteEditor"]="Editor de nota", ["WidgetSettings"]="Configurações do widget", ["ZoneSettings"]="Configurações da zona",
        ["ZoneName"]="Nome da zona", ["FontSize"]="Tamanho da fonte",
        ["General"]="Geral", ["Appearance"]="Aparência", ["Windows"]="Janelas", ["Wallpaper"]="Papel de parede",
        ["Hotkeys"]="Atalhos", ["Performance"]="Desempenho", ["Behavior"]="Comportamento", ["Theme"]="Tema",
        ["Language"]="Idioma", ["AutoTheme"]="Tema automático (Windows)", ["DoubleClick"]="Duplo clique",
        ["AskExe"]="Perguntar antes de .exe", ["HideTray"]="Minimizar para bandeja", ["StartTray"]="Iniciar na bandeja", ["AutoStart"]="Iniciar com Windows",
        ["Display"]="Exibição", ["GridSize"]="Tamanho da grade", ["TitleHeight"]="Altura do título", ["TitleFont"]="Fonte do título",
        ["Grid"]="Grade", ["DotGrid"]="Grade de pontos", ["ShowHUD"]="Mostrar HUD", ["ShowMinimap"]="Mostrar minimapa", ["FileLabels"]="Rótulos de arquivos",
        ["Colors"]="Cores", ["BgColor2"]="Cor de fundo", ["GridColor"]="Cor da grade", ["AxisColor"]="Cor dos eixos",
        ["SnapGrid"]="Encaixar na grade", ["SnapWin"]="Encaixar em janelas", ["SnapScreen"]="Encaixar nas bordas",
        ["SnapTol"]="Tolerância (px)", ["WinW"]="Largura da janela", ["WinH"]="Altura da janela", ["AnimSpeed"]="Velocidade da animação",
        ["WallFolder"]="Pasta de papéis de parede", ["Slideshow"]="Apresentação", ["Interval"]="Intervalo (s)", ["Mode"]="Modo",
        ["HotkeysTitle"]="Ctrl / Shift / Alt + tecla (F1–F12 sem modificador)", ["HotkeysCard"]="Atalhos de teclado",
        ["MinimizeGlobal"]="Minimizar (global)", ["ZoomFit"]="Mostrar tudo", ["NextBg"]="Próximo fundo",
        ["ToggleGrid"]="Grade", ["Refresh"]="Atualizar", ["SaveLayout"]="Salvar layout", ["SearchPalette"]="Paleta de comandos",
        ["Rendering"]="Renderização", ["GpuCache"]="Renderizador GPU com cache", ["Throttle"]="Limitar ao arrastar", ["AutoSavePos"]="Salvar posições automaticamente",
        ["HiddenProcs"]="Processos ocultos", ["Add"]="Adicionar", ["Remove"]="Remover", ["Search"]="Buscar...", ["Apply"]="Aplicar",
        ["DeleteZone"]="Excluir zona", ["DeleteNote"]="Excluir nota", ["DeleteWidget"]="Excluir widget",
        ["ConfirmRunExe"]="Executar este arquivo?", ["Warning"]="Aviso", ["ErrorOpenFile"]="Falha ao abrir o arquivo:",
        ["ResetSettings"]="Redefinir? (Janelas, notas e arquivos são mantidos)", ["Confirm"]="Confirmação", ["ErrorFile"]="Erro de arquivo",
        ["HotkeyConflict"]="Conflito de atalhos! Atribua teclas diferentes.", ["Info"]="Informação", ["RestartRequired"]="O idioma é aplicado ao reiniciar.",
        ["System"]="Monitor do sistema", ["Weather"]="Clima", ["Clock"]="Relógio",
        ["WeatherInfo"]="Atualiza a cada 15 minutos.\nCidade: Moscou", ["TrayMinimized"]="Minimizado para a bandeja.",
        ["EmptyDesktop"]="A área de trabalho está vazia", ["DragFilesHint"]="Arraste arquivos aqui ou clique com o botão direito",
        ["DrawMode"]="Desenho", ["Error"]="Erro", ["DoubleClickToEdit"]="Duplo clique para editar", ["PresentationSlide"]="Slide",
        ["WeatherClear"]="Limpo", ["WeatherCloudy"]="Nublado", ["WeatherFog"]="Neblina", ["WeatherRain"]="Chuva",
        ["WeatherSnow"]="Neve", ["WeatherThunder"]="Tempestade", ["WeatherOvercast"]="Encoberto", ["WeatherNoNetwork"]="Sem rede", ["WeatherLoading"]="Carregando...",
        ["WindowsCount"]="Janelas", ["DiscardChanges"]="Descartar alterações não salvas?",
        ["ImageTooLarge"]="Imagem muito grande (máx. 50 MB, 8192×8192)", ["AddText"]="Texto", ["AddImage"]="Foto", ["PresentationEditor"]="Editor de nota",
        ["Marketplace"]="Loja de mods", ["Install"]="Baixar e instalar", ["Loading"]="Carregando...",
        ["CompileError"]="Erro de compilação do mod:", ["ModInstalled"]="Mod instalado!"
    };

    // ── 中文 ────────────────────────────────────────────────────
    private static Dictionary<string, string> Zh() => new()
    {
        ["AppName"]="EndlessDesktop", ["Open"]="打开", ["Exit"]="退出",
        ["AddWidget"]="添加小组件", ["AddNote"]="添加便签", ["AddZone"]="添加区域",
        ["Settings"]="设置...", ["Actions"]="窗口操作", ["Pin"]="置顶", ["Unpin"]="取消置顶",
        ["Maximize"]="打开", ["Minimize"]="最小化", ["Close"]="关闭",
        ["Align"]="对齐", ["Left"]="左对齐", ["Right"]="右对齐", ["Top"]="顶部对齐",
        ["Bottom"]="底部对齐", ["CenterH"]="水平居中", ["CenterV"]="垂直居中",
        ["OpenFile"]="打开文件", ["ShowInExplorer"]="在资源管理器中显示", ["CopyPath"]="复制路径",
        ["OpenTerminal"]="在终端中打开", ["Delete"]="删除",
        ["Save"]="保存", ["Cancel"]="取消", ["Reset"]="重置", ["Export"]="导出", ["Import"]="导入",
        ["Font"]="字体", ["Size"]="大小", ["Color"]="颜色", ["BgColor"]="背景色", ["TextColor"]="文字颜色",
        ["AccentColor"]="强调色", ["ShowShadow"]="显示阴影", ["Width"]="宽度", ["Height"]="高度",
        ["ShowTime"]="显示时间", ["FormatTime"]="格式 (HH:mm)", ["ShowDate"]="显示日期",
        ["FormatDate"]="格式 (dd.MM.yy)", ["DayOfWeek"]="星期", ["ShowCpu"]="显示 CPU", ["ShowRam"]="显示内存",
        ["NoteEditor"]="便签编辑器", ["WidgetSettings"]="小组件设置", ["ZoneSettings"]="区域设置",
        ["ZoneName"]="区域名称", ["FontSize"]="字号",
        ["General"]="常规", ["Appearance"]="外观", ["Windows"]="窗口", ["Wallpaper"]="壁纸",
        ["Hotkeys"]="快捷键", ["Performance"]="性能", ["Behavior"]="行为", ["Theme"]="主题",
        ["Language"]="语言", ["AutoTheme"]="跟随系统主题", ["DoubleClick"]="双击",
        ["AskExe"]="运行 .exe 前询问", ["HideTray"]="最小化到托盘", ["StartTray"]="启动到托盘", ["AutoStart"]="开机自启",
        ["Display"]="显示", ["GridSize"]="网格大小", ["TitleHeight"]="标题栏高度", ["TitleFont"]="标题字号",
        ["Grid"]="网格", ["DotGrid"]="点状网格", ["ShowHUD"]="显示 HUD", ["ShowMinimap"]="显示小地图", ["FileLabels"]="文件标签",
        ["Colors"]="颜色", ["BgColor2"]="背景颜色", ["GridColor"]="网格颜色", ["AxisColor"]="坐标轴颜色",
        ["SnapGrid"]="吸附到网格", ["SnapWin"]="吸附到窗口", ["SnapScreen"]="吸附到边缘",
        ["SnapTol"]="容差 (px)", ["WinW"]="窗口宽度", ["WinH"]="窗口高度", ["AnimSpeed"]="动画速度",
        ["WallFolder"]="壁纸文件夹", ["Slideshow"]="幻灯片", ["Interval"]="间隔 (秒)", ["Mode"]="模式",
        ["HotkeysTitle"]="Ctrl / Shift / Alt + 按键（F1–F12 可不带修饰键）", ["HotkeysCard"]="快捷键",
        ["MinimizeGlobal"]="最小化（全局）", ["ZoomFit"]="显示全部", ["NextBg"]="下一张壁纸",
        ["ToggleGrid"]="网格", ["Refresh"]="刷新", ["SaveLayout"]="保存布局", ["SearchPalette"]="命令面板",
        ["Rendering"]="渲染", ["GpuCache"]="带缓存的 GPU 渲染", ["Throttle"]="拖动时降帧", ["AutoSavePos"]="自动保存位置",
        ["HiddenProcs"]="隐藏的进程", ["Add"]="添加", ["Remove"]="移除", ["Search"]="搜索...", ["Apply"]="应用",
        ["DeleteZone"]="删除区域", ["DeleteNote"]="删除便签", ["DeleteWidget"]="删除小组件",
        ["ConfirmRunExe"]="确定运行此可执行文件？", ["Warning"]="警告", ["ErrorOpenFile"]="无法打开文件：",
        ["ResetSettings"]="重置设置？（窗口、便签和文件会保留）", ["Confirm"]="确认", ["ErrorFile"]="文件错误",
        ["HotkeyConflict"]="快捷键冲突！请分配不同的按键。", ["Info"]="信息", ["RestartRequired"]="语言将在重启后生效。",
        ["System"]="系统监视器", ["Weather"]="天气", ["Clock"]="时钟",
        ["WeatherInfo"]="每 15 分钟更新。\n城市：莫斯科", ["TrayMinimized"]="已最小化到托盘。",
        ["EmptyDesktop"]="桌面为空", ["DragFilesHint"]="拖放文件到此处，或右键单击",
        ["DrawMode"]="绘图", ["Error"]="错误", ["DoubleClickToEdit"]="双击编辑", ["PresentationSlide"]="幻灯片",
        ["WeatherClear"]="晴", ["WeatherCloudy"]="多云", ["WeatherFog"]="雾", ["WeatherRain"]="雨",
        ["WeatherSnow"]="雪", ["WeatherThunder"]="雷雨", ["WeatherOvercast"]="阴", ["WeatherNoNetwork"]="无网络", ["WeatherLoading"]="加载中...",
        ["WindowsCount"]="窗口", ["DiscardChanges"]="放弃未保存的更改？",
        ["ImageTooLarge"]="图片过大（最大 50 MB，8192×8192）", ["AddText"]="文本", ["AddImage"]="图片", ["PresentationEditor"]="便签编辑器",
        ["Marketplace"]="模组商店", ["Install"]="下载并安装", ["Loading"]="加载中...",
        ["CompileError"]="模组编译错误：", ["ModInstalled"]="模组已安装！"
    };
}
