# Аудит кастомизации: что ещё мешает «кастомизировать абсолютно всё»

Дата: 2026-12-17. Проверялся `C:\EndlessDesktop` после этапа 7 (мост `Css/CssSkin.cs`).
Сборка: `dotnet build` — 0 предупреждений, 0 ошибок. Все 8 наборов self-тестов проходят
(`css`, `theme`, `selectors`, `tokens`, `docs`, `invariants`, `integration`, `dialogs`).

> Предыдущая версия этого документа (2026-12-16) описывала состояние «движок есть, но не подключён».
> Это уже неверно: мост построен, селекторы классов и состояния влияют на пиксели. Ниже — только
> то, что осталось.

---

## 0. Что уже работает (не переделывать)

| Работает | Где |
|---|---|
| Мост DOM→каскад с кэшем по (тег, классы, состояние, `data-state`) | `Css\CssSkin.cs` |
| Каскад: специфичность, `!important`, порядок | `Css\CssStyleEngine.cs:108-155` |
| Окна: рамка, плашка, заголовок, кнопки, grip + `:hover/:selected/:checked` + `data-state` | `Form1.Chrome.cs` (19 вызовов `CssSkin`) |
| Холст: фон, сетка, оси, оси-линии, snap-guide, marquee, HUD, миникарта, зона, файлы, пустая подсказка | `Form1.Render.cs` (33 вызова) |
| Диалоги и контролы: `.dialog`, `.button*`, `.text-input`, `.list-item`, `.menu*`, `.scrollbar` | `UiKit.cs` (45), `TextField.cs`, `DialogHelpers.cs` |
| Виджеты: `.widget`, рамка, gauge | `ModKit.cs`, `WidgetsRenderer.cs` |
| `@media`: `prefers-color-scheme`, `prefers-reduced-motion`, `forced-colors`, `min/max-width` | `Css\CssMedia.cs:58-100` |
| Условные переменные (`--x` внутри `@media`) не применяются безусловно | `CssTheme.cs:126-131`, `EffectiveVariables` |
| Типографика: `--font-family`, роли размеров/веса, пересборка шрифтов | `UiKit.cs:98-118`, `RebuildFonts` |
| Live-reload, линтер, `--selftest-integration` | `Css\CssThemeWatcher.cs`, `Css\CssValidator.cs` |

Дальше — пробелы, сгруппированные по цене закрытия.

---

## 1. Крупнейший разрыв: панель рисования вообще вне темы

`Form1.Paint.cs` (843 строки) не содержит ни одного вызова `CssSkin`/`CssDom` — ноль.

| Что зашито | Строки |
|---|---|
| 55 × `Color.FromArgb` + 2 именованных цвета | `:197, 220-257, 268, 287, 752, 755, 769-773` |
| Палитра из 16 цветов как статический массив | `:34-37` (`PaintPalette`) |
| 7 скруглений как долей от размера (`*0.28f`, `*0.24f`, `*0.3f`) | `:221, 232-234, 244-246, 254, 289` |
| Раскладка панели: `baseHeight = 468f`, `cell = 34`, `gap = 6`, `pad = 12`, `colorBox = 44`, `sliderH = 38` | `:132-146` |
| 3 размера шрифта литералами | `:201, 258, 278` |
| 2 длительности анимации | `:190` (`10f`), `:212` (`22f`) |
| Пипетка возвращает цвета интерфейса, а не токены | `:752, 755, 769-773` |

Причина, по которой это не покрыто: панель рисуется прямо в `OnPaint` формы
(`Form1.Render.cs:192`), а не как `Control`, поэтому `CssStateBinder.Track` её не видит.
Классы `CssDom.PaintPanel` / `CssDom.PaintTool` объявлены (`Css\CssDom.cs:51-52`), но
**не используются нигде** — grep даёт только определение.

Что нужно: контракт классов `paint-panel`, `paint-tool`, `paint-swatch`, `paint-slider`
и перевод `BuildPaintLayout`/`DrawPaintItem` на `CssSkin.Int/Color` (~30 точек).

---

## 2. Шесть диалогов: классы приходят, но отрисовка их не читает

`CssStateBinder.Track(form)` в `DialogHelpers.cs:62` действительно навешивает классы на все
контролы диалога (через `AutoClasses`, `Css\CssStateBinder.cs:266-289`). Но собственная
отрисовка диалогов (`Paint +=`, `DrawItem`) рисует литералами, поэтому тема меняет только
`BackColor/ForeColor/Font` стандартных контролов.

| Файл | `CssSkin.` | Что зашито |
|---|---|---|
| `SettingsForm.cs` (693 стр.) | **0** | ~44 layout-литерала, `HotkeyBox` (`:649-692`) полностью свой `OnPaint` с радиусом 6 |
| `MarketplaceForm.cs` (502 стр.) | **0** | свой `DrawItem` (`:320-366`), радиусы `12f/1.5f/10f`, `Warn`/`Good` литералами (`:37-38`), собственный `new Font("Segoe UI Semibold", 15f)` (`:36`) |
| `CommandPaletteForm.cs` (249 стр.) | **0** | `DrawRow` рисует `Sx.Accent`/`Sx.CardDark`, радиусы 8/6, `ItemHeight = 46` |
| `ModEditorForm.cs` (320 стр.) | **0** | цвета редактора кода `(24,24,30)`/`(220,224,232)`/`(255,150,150)` (`:110-125`) |
| `WidgetEditForm.cs` (149 стр.) | **0** | только layout |
| `ZoneEditForm.cs` (110 стр.) | **0** | 2 цвета, только layout |
| `Form1.Menus.cs` (470 стр.) | **0** | визуала нет (рендер в `UiKit`), 1 русская строка |

Отдельно: `ColorSwatch` получает класс строкой `"swatch"` (`UiKit.cs:546`), а не из `CssDom` —
единственный такой случай, класс нигде не документирован.

---

## 3. Мёртвые токены: 45 из 67 полей `Sx` не читаются нигде

Посчитано по всем файлам, кроме `UiKit.cs`/`CssTheme.cs`/`SelfTest.cs` (там только объявление
и присваивание `X = v.X`). Линтер (`CssValidator.KnownTokens`, `Css\CssValidator.cs:15-47`)
считает эти токены известными — значит **пользователь не получает предупреждения**, что
свойство ни на что не влияет.

```
AccentHover AccentPress HoverItem AccentText FocusRing Link SelectionBg SelectionText
DisabledColor DisabledOpacity InfoColor WindowBorderColor ShadowColor ShadowBlur BackdropBlur
ScrollbarBg ScrollbarThumb ScrollbarThumbHover TooltipBg TooltipText BadgeBg BadgeText
ProgressBg ProgressFill SliderTrack SliderThumb CheckboxBg CheckboxCheck TabBg TabActiveBg
MenuShadow IconColor IconColorHover FontSizeBase FontSizeSmall LineHeight LetterSpacing
FontWeightBold SpacingDense FontSizeTitle FontSizeSubheader FontWeightNormal FontWeightSemibold
TransitionEasing Spacing
```

Замечания:

- `--tooltip-bg/--tooltip-text` и `--badge-*`/`--progress-*` не могут работать в принципе:
  своего тултипа, бейджа и прогресс-бара в приложении **нет** (grep `class .*Tooltip` = 0).
  Либо реализовать компоненты, либо убрать токены из `KnownTokens`, чтобы линтер честно предупреждал.
- `--selection-bg/--selection-text` (`Sx.SelectionBg/SelectionText`) — то же: выделение текста
  рисует сам WinForms.
- `--font-size-base`/`--font-size-small`/`--font-weight-*`/`--spacing` фактически работают
  **косвенно** — через `RebuildFonts()` (`UiKit.cs:98`), а не как поля. Прямые поля мертвы,
  но токены действуют; в таблице выше они для честности.
- Плоские токены `--title-font`, `--plate-height`, `--window-border`, `--shadow`, `--opacity`
  компилируются в `CssTheme.Values` (`CssTheme.cs:167-171`), но не читаются нигде — 0 обращений.
- `--z-shadow`, `--z-menu`, `--z-tooltip`, `--backdrop-tint`, `--theme-name`, `--theme-version`
  (`Css\CssValidator.cs:44-47`) не читаются вообще и не имеют смысла: у приложения нет слоёв
  (порядок задан порядком вызовов в `OnPaint`).

---

## 4. `@media` учитывается только по размеру монитора, а не окна

`CssSkin.BuildMediaContext()` (`CssSkin.cs:66-76`) один раз берёт `Screen.PrimaryScreen.WorkingArea`
и кэширует результат в `_media` до смены темы. Следствие:

- `@media (max-width: 900px)` в примере темы (`themes/example.css:126`) на 4K-мониторе
  **никогда** не сработает, даже если окно приложения сжато до 600 px;
- при перетаскивании окна между мониторами с разным разрешением контекст не пересчитывается;
- документация (`docs/theming.md`) прямо говорит «рабочая область монитора», то есть это
  осознанное решение, но для адаптивных тем оно делает `@media` почти бесполезным.

Что нужно: пересчитывать `CssMediaContext.WithSize(ClientSize)` при `Resize` и при смене
темы — но тогда `@media`-стили меняют раскладку на каждом кадре; см. п. 9 (пересчёт каскада
уже кэширован, так что дёшево).

---

## 5. `data-*` — реализован только `data-state`

`CssDom.Attributes` (`Css\CssDom.cs:126-136`) документирует 8 атрибутов. В рантайм попадает
**один**: `data-state` (`CssSkin.cs:91`). Функциональность `.Attr()` в `CssSkin` вообще не
выставлена — `CssSkin.Style(classes, state, tag, dataState)` принимает только строку `data-state`.

Не выставляются: `data-window-id`, `data-kind`, `data-widget-id`, `data-zone-id`, `data-theme`,
`data-reduced-motion`, `data-forced-colors`.

Следствие: селекторы вида `[data-kind="danger"]`, `[data-widget-id="clock"]`
(`docs/theming.md:50-51`, `SelfTest.cs:479-483`) валидны в документации и проходят
self-тест, но в живом интерфейсе не совпадут никогда.

`data-theme="light|dark"` особенно важен: без него тема не может отличить тёмный режим от
светлого селектором, только через `@media (prefers-color-scheme)`.

---

## 6. Логика раскладки: `width/height/margin/padding/gap` почти не читаются

Движок принимает любое свойство (`CssComputedStyle.Values` — свободный словарь), но приложение
читает только 16 имён:

```
background, background-image, border-color, border-radius, border-width,
box-shadow-alpha, box-shadow-spread, color, color-widget, font-family, font-size,
icon-color, outline-color, padding, selection-background, selection-radius
```

Вне списка:

| Свойство | Статус |
|---|---|
| `width` / `height` / `min-width` / `max-width` | не читается нигде — размеры контролов задаются кодом (`new Size(120, 34)` в `UiKit.cs:295` и др.) |
| `margin` / `gap` | не читается; отступы только `Point`-литералами |
| `padding` | читается **один раз** — `Form1.Chrome.cs:190` (плашка окна) |
| `opacity` | не читается; прозрачность только через альфу литералов |
| `transform` / `filter` / `transition` / `animation-*` | **не читаются нигде** — парсер (`Css\CssAnimation.cs:145-250`) и `@keyframes` (`CssSyntax.cs:361`) есть, вызовов в отрисовке нет; self-тест зелёный, эффекта ноль |
| `content` (`::before`/`::after`) | движок умеет (`CssStyleEngine.cs:117-127`), но `CssSkin` псевдоэлемент не передаёт и никто не вызывает |
| `z-index` / `position` / `display` / `overflow` / `cursor` | не читаются |

Нестандартные имена, придуманные в этой итерации (работают, но в CSS их нет и в `docs/theming.md`
они не описаны как «свои»): `box-shadow-spread`, `box-shadow-alpha`, `selection-radius`,
`selection-background`, `color-widget`. Их стоит либо переименовать в `--`-токены
(`--window-shadow-spread`), либо задокументировать в разделе «расширения».

---

## 7. Типографика: токены есть, применения нет

- `Sx.LineHeight`, `Sx.LetterSpacing`, `Sx.FontWeightBold/Normal/Semibold` — 0 чтений.
  Межстрочный и межбуквенный интервал не применяются нигде: `StringFormat` задаётся в
  `Form1.Render.cs:24-30` и `ModKit.cs:16-24` без этих значений.
- `--font-size-base`/`--font-size-small` действуют только через `RebuildFonts()`, то есть
  меняют все шрифты разом; точечно (`.window-title { font-size: 9px }`) — только там, где
  код явно спрашивает `font-size` (сейчас: плашка окна, `CssStateBinder` для стандартных).
- Иконочный шрифт `Segoe MDL2 Assets` с размерами `13f`/`10f` зашит (`UiKit.cs:111-112`),
  токена нет.
- Заголовок окна по-прежнему берёт размер из `_settings.TitleFontSize` (`Form1.Chrome.cs:200`),
  а не из `--title-font`; CSS переопределяет его только если селектор задан (fallback — JSON).

---

## 8. Оформление, которое тема не видит вообще

| Место | Почему |
|---|---|
| Превью окон на холсте | рисует DWM (Windows) — содержимое недоступно |
| Системное меню трея, balloon-подсказки | ОС |
| Курсоры | зашиты (`Cursors.Hand`, `Cursors.SizeNWSE`); `cursor` не читается |
| Обои | `--wallpaper-image` работает (data-URI), а `--wallpaper-opacity` и `--wallpaper-blur` **не читаются** (`CssValidator.cs:41` их знает, код — нет) |
| Палитра цветов рисования | массив в коде (`Form1.Paint.cs:34-37`) |
| Пресеты `ModernColorDialog` (10 цветов) и HSV-градиенты | зашиты (`ModernColorDialog.cs:75-77, 232`) |
| Звуки | нет вообще (ни токена, ни файла) |
| Тексты интерфейса | 25 русских строк вне `Lang`: `ModEditorForm.cs` 17, `SettingsForm.cs` 7, `Form1.Menus.cs` 1 |

---

## 9. Конфликт двух источников правды: `CanvasSettings` (JSON) vs CSS

Не закрыт. `OnLivePreview` (`Form1.Menus.cs:441-468`) копирует из черновика настроек
`BgColor`, `GridColor`, `AxisColor`, `TitleBarHeight`, `TitleFontSize`, `WidgetCornerRadius`,
`WidgetOpacity`, `AnimationSpeed`. CSS-тема перекрывает их **только если** задаёт
соответствующий селектор или токен:

```csharp
// Form1.Render.cs:52 — CSS важнее, JSON — fallback
Color gridColor = CssSkin.Color(CssDom.CanvasGrid, "color", ThemeColor("grid-color", _settings.GridColor), ...);
```

Пользователь не может понять, что на что влияет: слайдер «Размер сетки» в Настройках меняет
`GridSize` (шаг), а цвет сетки — только если тема его не задала. Единого окна правды нет.

---

## 10. UX кастомизации: темы нет в интерфейсе

`SettingsForm.cs:252-261` — один `ComboBox` со списком файлов из папки и кнопка «Папка тем».
Всё остальное делается правкой `.css` руками.

Нет:

1. **Редактора** — ни одного способа поменять токен из UI.
2. **Предпросмотра** — тема видна только после применения ко всему приложению
   (`ApplyCssTheme` вызывается при закрытии настроек, `Form1.Menus.cs:411`).
3. **Панели диагностики** — ошибки идут только в лог (`Form1.cs:845-849`,
   `LogThemeDiagnostics`); в диалоге их не видно.
4. **Списка токенов** с текущими значениями и описанием.
5. **Импорта/экспорта** темы одним файлом, установки из URL/маркетплейса.
6. **Выбора базовой темы** (`extends` есть в CSS, но UI о нём не знает).
7. **Сброса отдельного токена** к значению по умолчанию.
8. **Индикатора «этот токен ни на что не влияет»** — с учётом п. 3.

Раздел «Тема сообщества» находится внутри вкладки «Внешний вид» вместе с настройками
холста — визуально не отличается от JSON-настроек, что усиливает путаницу из п. 9.

---

## 11. Что осталось от честных ограничений платформы

| Ограничение | Причина |
|---|---|
| Скругления, тени, переходы, псевдоэлементы у **стандартных** WinForms-контролов | GDI+ не поддерживает; применяются только `BackColor/ForeColor/Font` (`CssStateBinder.cs:135-175`) |
| Содержимое превью окон | DWM |
| Системный тултип, меню трея | ОС |
| Курсоры: только выбор из набора | ОС |
| `filter: drop-shadow()` | не поддерживается, парсер предупреждает (`Css\CssAnimation.cs:232`) |

Всё остальное из списков выше — достижимо, если дописать чтение свойств.

---

## 12. План закрытия (по убыванию эффекта на «абсолютную кастомизацию»)

### P0 — без этого «абсолютно всё» недостижимо

1. **`data-*` в `CssSkin`.** Расширить `Style(...)` до словаря атрибутов и выставлять
   `data-theme`, `data-kind`, `data-widget-id`, `data-zone-id`, `data-reduced-motion`,
   `data-forced-colors`. Это самый дешёвый пункт и он открывает половину документации.
2. **Пересчёт `@media` по размеру окна** (`CssSkin.BuildMediaContext` + `Resize`).
3. **Панель рисования** — контракт классов + перевод на `CssSkin` (п. 1).
4. **`opacity` / `width` / `height` / `margin` / `gap`** — читать в местах, где сейчас литералы.

### P1 — покрытие элементов

5. Шесть диалогов: `SettingsForm` (включая `HotkeyBox`), `MarketplaceForm.DrawItem`,
   `CommandPaletteForm.DrawRow`, `ModEditorForm` (токены `--code-bg/--code-fg`), `WidgetEditForm`,
   `ZoneEditForm`.
6. `transition` / `@keyframes` / `transform` / `filter` — подключить `CssAnimation` к реальной
   отрисовке (сейчас используется только `--transition-duration` и `--animation-speed`).
7. `::before`/`::after` — передавать псевдоэлемент через `CssSkin` и поддержать `content`.
8. Добить мёртвые токены: либо реализовать (`--tooltip-*`, `--badge-*`, `--progress-*`,
   `--icon-*`, `--menu-shadow`, `--scrollbar-bg`, `--window-border-color`, `--shadow-*`,
   `--wallpaper-opacity/blur`), либо убрать их из `KnownTokens`, чтобы линтер предупреждал.
9. Применять `--line-height`, `--letter-spacing`, `--font-weight-*` в `StringFormat`/шрифтах.

### P2 — UX

10. Редактор темы: список токенов с текущими значениями и описанием, живой предпросмотр,
    панель диагностики, импорт/экспорт, сброс одного токена.
11. Убрать дубли `CanvasSettings` ↔ CSS: JSON — только раскладка, всё оформление — CSS.
12. Вынести 25 оставшихся русских строк в `Lang`; добавить возможность теме переопределять
    тексты (`content` для подписей или `--text-*`).

---

## 13. Как проверять

```powershell
dotnet build -c Debug -p:BaseOutputPath=C:\EndlessDesktop\.build\bin\ -p:BaseIntermediateOutputPath=C:\EndlessDesktop\.build\obj\
EndlessDesktop.exe --selftest-css          # парсер/линтер
EndlessDesktop.exe --selftest-theme        # файлы, @import, extends, live-reload
EndlessDesktop.exe --selftest-selectors    # селекторы и состояния
EndlessDesktop.exe --selftest-tokens       # полнота токенов
EndlessDesktop.exe --selftest-docs         # соответствие документации
EndlessDesktop.exe --selftest-invariants   # настройки и раскладка
EndlessDesktop.exe --selftest-integration  # тема реально меняет значения отрисовки
EndlessDesktop.exe --selftest-dialogs      # все диалоги создаются без показа
```

Важно: `bin/` и `obj/` в этом рабочем каталоге недоступны для записи (ACL), поэтому сборка
идёт с перенаправлением в `.build/` — это не ошибка проекта.

Для каждого закрытого пункта добавлять проверку в `--selftest-integration`: она должна
проверять **значение, которым рисуется кадр**, а не только результат `Compute`.
