using System.Collections.Generic;

namespace EndlessDesktop;

public static class Lang
{
    public static string CurrentCode { get; set; } = "ru";
    public static Dictionary<string, string> Strings = new();

    static Lang() { SetLanguage("ru"); }

    public static void SetLanguage(string code)
    {
        CurrentCode = code;
        Strings = code switch
        {
            "en" => English(),
            "es" => English(),
            "fr" => English(),
            "de" => English(),
            "zh" => English(),
            "ja" => English(),
            "pt" => English(),
            "it" => English(),
            "ko" => English(),
            _ => Russian()
        };
    }

    public static string Get(string key)
    {
        return Strings.TryGetValue(key, out var val) ? val : key;
    }

    private static Dictionary<string, string> Russian() => new()
    {
        {"AppName", "EndlessDesktop"}, {"Open", "Открыть"}, {"Exit", "Выход"},
        {"AddWidget", "Добавить виджет"}, {"AddNote", "Добавить заметку"}, {"AddZone", "Добавить зону"},
        {"Settings", "Настройки..."}, {"Actions", "Действия с окном"},
        {"Pin", "Закрепить поверх"}, {"Unpin", "Открепить"}, {"Maximize", "Развернуть на весь экран"},
        {"Minimize", "Свернуть"}, {"Close", "Закрыть"},
        {"Align", "Выровнять"}, {"Left", "По левому краю"}, {"Right", "По правому краю"},
        {"Top", "По верхнему краю"}, {"Bottom", "По нижнему краю"}, {"CenterH", "По центру (горизонт.)"}, {"CenterV", "По центру (вертик.)"},
        {"OpenFile", "Открыть"}, {"CopyPath", "Копировать путь"}, {"OpenTerminal", "Открыть в терминале"}, {"Delete", "Удалить"},
        {"Save", "Сохранить"}, {"Cancel", "Отмена"}, {"Reset", "Сбросить"}, {"Export", "Экспорт"}, {"Import", "Импорт"},
        {"Font", "Шрифт"}, {"Size", "Размер"}, {"Color", "Цвет"},
        {"BgColor", "Цвет фона"}, {"TextColor", "Цвет текста"}, {"AccentColor", "Цвет графика"},
        {"ShowShadow", "Показывать тень"}, {"Width", "Ширина"}, {"Height", "Высота"},
        {"ShowTime", "Показывать время"}, {"FormatTime", "Формат (HH:mm)"}, {"ShowDate", "Показывать дату"}, {"FormatDate", "Формат (dd.MM.yy)"}, {"DayOfWeek", "День недели"},
        {"ShowCpu", "Показывать ЦП"}, {"ShowRam", "Показывать ОЗУ"},
        {"NoteEditor", "Редактор заметки"}, {"WidgetSettings", "Настройки виджета"}, {"ZoneSettings", "Настройки зоны"},
        {"ZoneName", "Название зоны"}, {"FontSize", "Размер шрифта"},
        {"General", "Общие"}, {"Appearance", "Внешний вид"}, {"Windows", "Окна"}, {"Wallpaper", "Обои"}, {"Hotkeys", "Клавиши"}, {"Performance", "Производительность"},
        {"Behavior", "Поведение"}, {"Theme", "Тема"}, {"Language", "Язык"},
        {"AutoTheme", "Авто-тема (по Windows)"}, {"DoubleClick", "Двойной клик"}, {"AskExe", "Спрашивать перед .exe"},
        {"HideTray", "Скрывать в трей"}, {"StartTray", "Старт в трее"}, {"AutoStart", "Автозапуск с Windows"},
        {"Display", "Отображение"}, {"GridSize", "Размер сетки"}, {"TitleHeight", "Высота заголовка"}, {"TitleFont", "Шрифт заголовка"},
        {"Grid", "Сетка"}, {"DotGrid", "Точечная сетка"}, {"ShowHUD", "Показывать HUD"}, {"ShowMinimap", "Показывать миникарту"}, {"FileLabels", "Подписи файлов"},
        {"Colors", "Цвета"}, {"BgColor2", "Цвет фона"}, {"GridColor", "Цвет сетки"}, {"AxisColor", "Цвет осей"},
        {"SnapGrid", "Прилипание к сетке"}, {"SnapWin", "Прилипание к окнам"}, {"SnapScreen", "Прилипание к краям"}, {"SnapTol", "Допуск (px)"}, {"WinW", "Ширина окна"}, {"WinH", "Высота окна"}, {"AnimSpeed", "Скорость анимации"},
        {"WallFolder", "Папка с обоями"}, {"Slideshow", "Включить слайдшоу"}, {"Interval", "Интервал (сек)"}, {"Mode", "Режим"},
        {"HotkeysTitle", "Ctrl / Shift / Alt + клавиша (F1–F12 можно без модификатора)"}, {"HotkeysCard", "Горячие клавиши"},
        {"MinimizeGlobal", "Свернуть (глобально)"}, {"ZoomFit", "Zoom-to-fit"}, {"NextBg", "Следующий фон"}, {"ToggleGrid", "Сетка"}, {"Refresh", "Обновить"}, {"SaveLayout", "Сохранить layout"},
        {"Rendering", "Рендеринг"}, {"GpuCache", "Кэширующий GPU-рендер"}, {"Throttle", "Троттлинг при перетаскивании"}, {"AutoSavePos", "Автосохранение позиций"},
        {"HiddenProcs", "Скрытые процессы"}, {"Add", "Добавить"}, {"Remove", "Удалить"},
        {"Search", "Поиск..."}, {"Apply", "Применить"},
        
        {"DeleteZone", "Удалить зону"}, {"DeleteNote", "Удалить заметку"}, {"DeleteWidget", "Удалить виджет"},
        {"ConfirmRunExe", "Вы уверены, что хотите запустить исполняемый файл?"}, {"Warning", "Предупреждение"}, {"ErrorOpenFile", "Не удалось открыть файл:"},
        {"ResetSettings", "Сбросить все настройки? (Расположение окон и файлы сохранятся)"}, {"Confirm", "Подтверждение"}, {"ErrorFile", "Ошибка файла"},
        {"HotkeyConflict", "Конфликт горячих клавиш! Назначьте разные клавиши."}, {"Info", "Информация"}, {"RestartRequired", "Перезапустите приложение для применения языка."},
        {"System", "Системный монитор"}, {"Weather", "Настройки погоды"}, {"Clock", "Часы"}, {"WeatherInfo", "Данные обновляются каждый час.\nГород: Москва"},
        {"TrayMinimized", "Свернуто в трей."}, {"EmptyDesktop", "Рабочий стол пуст"}, {"DragFilesHint", "Перетащите файлы сюда или щёлкните правой кнопкой"},
        {"DrawMode", "Рисование"}, {"Error", "Ошибка"},
        {"DayMon", "Пн"}, {"DayTue", "Вт"}, {"DayWed", "Ср"}, {"DayThu", "Чт"}, {"DayFri", "Пт"}, {"DaySat", "Сб"}, {"DaySun", "Вс"},
        
        // Новые ключи для PPT
        {"AddText", "Текст"}, {"AddImage", "Фото"}, {"PresentationEditor", "Редактор презентации"}
    };

    private static Dictionary<string, string> English() => new()
    {
        {"AppName", "EndlessDesktop"}, {"Open", "Open"}, {"Exit", "Exit"},
        {"AddWidget", "Add Widget"}, {"AddNote", "Add Note"}, {"AddZone", "Add Zone"},
        {"Settings", "Settings..."}, {"Actions", "Window Actions"},
        {"Pin", "Pin on top"}, {"Unpin", "Unpin"}, {"Maximize", "Maximize"},
        {"Minimize", "Minimize"}, {"Close", "Close"},
        {"Align", "Align"}, {"Left", "Align Left"}, {"Right", "Align Right"},
        {"Top", "Align Top"}, {"Bottom", "Align Bottom"}, {"CenterH", "Center Horizontally"}, {"CenterV", "Center Vertically"},
        {"OpenFile", "Open"}, {"CopyPath", "Copy Path"}, {"OpenTerminal", "Open in Terminal"}, {"Delete", "Remove"},
        {"Save", "Save"}, {"Cancel", "Cancel"}, {"Reset", "Reset"}, {"Export", "Export"}, {"Import", "Import"},
        {"Font", "Font"}, {"Size", "Size"}, {"Color", "Color"},
        {"BgColor", "Background Color"}, {"TextColor", "Text Color"}, {"AccentColor", "Graph Color"},
        {"ShowShadow", "Show Shadow"}, {"Width", "Width"}, {"Height", "Height"},
        {"ShowTime", "Show Time"}, {"FormatTime", "Format (HH:mm)"}, {"ShowDate", "Show Date"}, {"FormatDate", "Format (dd.MM.yy)"}, {"DayOfWeek", "Day of Week"},
        {"ShowCpu", "Show CPU"}, {"ShowRam", "Show RAM"},
        {"NoteEditor", "Note Editor"}, {"WidgetSettings", "Widget Settings"}, {"ZoneSettings", "Zone Settings"},
        {"ZoneName", "Zone Name"}, {"FontSize", "Font Size"},
        {"General", "General"}, {"Appearance", "Appearance"}, {"Windows", "Windows"}, {"Wallpaper", "Wallpaper"}, {"Hotkeys", "Hotkeys"}, {"Performance", "Performance"},
        {"Behavior", "Behavior"}, {"Theme", "Theme"}, {"Language", "Language"},
        {"AutoTheme", "Auto Theme"}, {"DoubleClick", "Double Click"}, {"AskExe", "Ask before .exe"},
        {"HideTray", "Hide in Tray"}, {"StartTray", "Start in Tray"}, {"AutoStart", "Start with Windows"},
        {"Display", "Display"}, {"GridSize", "Grid Size"}, {"TitleHeight", "Title Height"}, {"TitleFont", "Title Font Size"},
        {"Grid", "Grid"}, {"DotGrid", "Dot Grid"}, {"ShowHUD", "Show HUD"}, {"ShowMinimap", "Show Minimap"}, {"FileLabels", "File Labels"},
        {"Colors", "Colors"}, {"BgColor2", "Background Color"}, {"GridColor", "Grid Color"}, {"AxisColor", "Axis Color"},
        {"SnapGrid", "Snap to Grid"}, {"SnapWin", "Snap to Windows"}, {"SnapScreen", "Snap to Edges"}, {"SnapTol", "Tolerance (px)"}, {"WinW", "Window Width"}, {"WinH", "Window Height"}, {"AnimSpeed", "Animation Speed"},
        {"WallFolder", "Wallpaper Folder"}, {"Slideshow", "Enable Slideshow"}, {"Interval", "Interval (sec)"}, {"Mode", "Mode"},
        {"HotkeysTitle", "Ctrl / Shift / Alt + Key (F1-F12 without modifier)"}, {"HotkeysCard", "Hotkeys"},
        {"MinimizeGlobal", "Minimize (Global)"}, {"ZoomFit", "Zoom-to-fit"}, {"NextBg", "Next Wallpaper"}, {"ToggleGrid", "Toggle Grid"}, {"Refresh", "Refresh"}, {"SaveLayout", "Save Layout"},
        {"Rendering", "Rendering"}, {"GpuCache", "Caching GPU Renderer"}, {"Throttle", "Throttle while dragging"}, {"AutoSavePos", "Auto-save positions"},
        {"HiddenProcs", "Hidden Processes"}, {"Add", "Add"}, {"Remove", "Remove"},
        {"Search", "Search..."}, {"Apply", "Apply"},
        
        {"DeleteZone", "Delete zone"}, {"DeleteNote", "Delete note"}, {"DeleteWidget", "Delete widget"},
        {"ConfirmRunExe", "Are you sure you want to run this executable?"}, {"Warning", "Warning"}, {"ErrorOpenFile", "Failed to open file:"},
        {"ResetSettings", "Reset all settings? (Window positions and files will be kept)"}, {"Confirm", "Confirmation"}, {"ErrorFile", "File error"},
        {"HotkeyConflict", "Hotkey conflict! Assign different keys."}, {"Info", "Information"}, {"RestartRequired", "Restart the app to apply language."},
        {"System", "System Monitor"}, {"Weather", "Weather Settings"}, {"Clock", "Clock"}, {"WeatherInfo", "Data updates every hour.\nCity: Moscow"},
        {"TrayMinimized", "Minimized to tray."}, {"EmptyDesktop", "Desktop is empty"}, {"DragFilesHint", "Drag files here or right-click"},
        {"DrawMode", "Drawing"}, {"Error", "Error"},
        {"DayMon", "Mon"}, {"DayTue", "Tue"}, {"DayWed", "Wed"}, {"DayThu", "Thu"}, {"DayFri", "Fri"}, {"DaySat", "Sat"}, {"DaySun", "Sun"},
        
        // Новые ключи для PPT
        {"AddText", "Text"}, {"AddImage", "Photo"}, {"PresentationEditor", "Presentation Editor"}
    };
}