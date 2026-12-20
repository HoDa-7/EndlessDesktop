# CSS-темизация EndlessDesktop

Внешний вид приложения настраивается обычным CSS-файлом — без сборки и правки кода.
Тема применяется **без перезапуска**: сохранили файл — интерфейс перерисовался.

- Куда класть: `%AppData%\EndlessDesktop\themes\<имя>.css`
  (кнопка «Папка тем» в Настройках → Оформление создаёт папку и кладёт `example.css`).
- Как выбрать: Настройки → Оформление → **Тема сообщества (CSS)**.
- Пример: [`themes/example.css`](../themes/example.css). Схема метаданных: [`docs/theme.schema.json`](theme.schema.json).

Это **прагматичный движок для WinForms, а не браузер**. Что поддерживается полностью,
что частично и чего нет — ниже, без умолчаний.

---

## 1. Ошибки и диагностика

Любая ошибка разбора попадает в `%AppData%\EndlessDesktop\log.txt` с позицией:

```
C:\Users\...\themes\my.css:12:9: error: Незакрытый комментарий /* ... */.
C:\Users\...\themes\my.css:1:1: warning: Устаревший токен --panel: используйте --sidebar.
C:\Users\...\themes\my.css:1:1: warning: Низкий контраст text ↔ card: 3.12:1 (WCAG требует ≥ 4.5:1).
```

Ошибка в теме **не ломает приложение**: проблемное объявление пропускается, остальное применяется.
`--selftest-theme` и `--selftest-css` проверяют движок без запуска интерфейса.

Линтер проверяет:

| Проверка | Что сообщает |
|---|---|
| Синтаксис | незакрытые блоки/комментарии, объявления без `:`, лишние `}` |
| Неизвестный токен | `--my-token` не читается интерфейсом (предупреждение) |
| Устаревший токен | `--panel` → `--sidebar` (с подсказкой замены) |
| Контраст WCAG | `text`/`text-muted`/`accent-text`/`tooltip`/`badge` на своих фонах, `error`/`accent` как UI-элементы |

Порог: **4.5:1** для обычного текста, **3:1** для крупного текста и нетекстовых элементов (WCAG AA).

---

## 2. Селекторы

Поддерживаются:

| Селектор | Пример | Примечание |
|---|---|---|
| `.class` | `.window-titlebar` | основной способ |
| `#id` | `#main-window` | редко нужен: id у элементов стабильны, но не уникальны |
| `[attr]` | `[data-state]` | наличие атрибута |
| `[attr=value]` | `[data-state="minimized"]` | также `~=`, `\|=`, `^=`, `$=`, `*=` |
| `:hover` | `.window-frame:hover` | из событий мыши |
| `:focus` | `.text-input:focus` | любой фокус |
| `:focus-visible` | `.text-input:focus-visible` | **только клавиатурный** фокус |
| `:active` | `.button:active` | кнопка мыши нажата |
| `:disabled` | `.button:disabled` | `Control.Enabled == false` |
| `:checked` | `.checkbox:checked` | `CheckBox`/`RadioButton` |
| `:nth-child(an+b)` | `.list-item:nth-child(2n+1)` | `odd`, `even`, `3`, `2n+1` |
| `::before` / `::after` | `.badge::before` | только для кастомно-рисуемых элементов |
| `:first-child` / `:last-child` / `:root` | `:root` | `:root` = переменные по умолчанию |

Комбинаторы потомков поддерживаются при разборе, но **применяется самый правый составной селектор**
(`.card .title` ведёт себя как `.title`) — в WinForms нет DOM-дерева с гарантированной иерархией.

### Каскад

1. `!important` побеждает всё.
2. Иначе — специфичность: `#id` (100) > класс/атрибут/псевдокласс (10) > тег/псевдоэлемент (1).
3. При равенстве — побеждает объявление, встреченное позже.

---

## 3. Функции значений

| Функция | Пример | Статус |
|---|---|---|
| `var(--x, fallback)` | `var(--accent, #60cdff)` | да, защита от циклов |
| `calc()` | `calc(4px * 3 + 2px)` | да, `+ - * /` и скобки |
| `color-mix()` | `color-mix(in srgb, #000, #fff 50%)` | да (в sRGB) |
| `hsl()` / `hsla()` | `hsl(199 100% 69%)` | да |
| `rgb()` / `rgba()` | `rgb(96 205 255 / 50%)` | да, оба синтаксиса |
| `lighten()` / `darken()` | `lighten(#000, 50%)` | да (совместимость) |
| `saturate()` / `desaturate()` | `saturate(#777, 20%)` | да (совместимость) |
| `#rgb`, `#rgba`, `#rrggbb`, `#aarrggbb` | `#60cdff` | да |
| именованные цвета | `white`, `Transparent` | да |

Неподдерживаемая конструкция даёт **явное предупреждение** с позицией, а не молчаливый игнор.

---

## 4. At-rules

| Правило | Поддержка |
|---|---|
| `@media (prefers-color-scheme: dark\|light)` | тема приложений Windows |
| `@media (prefers-reduced-motion: reduce)` | «Анимация элементов управления» (SPI) |
| `@media (forced-colors: active)` | режим высокой контрастности Windows |
| `@media (min-width: 900px)` / `max-width` | ширина клиентской области окна |
| `@media` через запятую / `and` | да |
| `@import "file.css"` | да, только локальные файлы, с защитой от циклов |
| `@keyframes name { from {} to {} }` | да, для кастомной отрисовки |
| `@theme { json }` | метаданные темы (можно и в комментарии `/* @theme {...} */`) |
| Остальные `@`-правила | предупреждение, правило пропускается |

`@import` по сети (`http://`, `https://`) **запрещён**: тема должна быть локальной.

---

## 5. Тема по умолчанию, `extends` и метаданные

Тема по умолчанию — значения в коде (`CssDefaults`). Пользовательский файл накладывается сверху.

```css
/* @theme { "name": "Aurora", "author": "community", "version": "1.0.0", "extends": "base" } */
```

`extends` загружает тему-родителя **раньше** собственных правил (как наследование): родитель задаёт
значения по умолчанию, дочерняя тема их переопределяет. Циклы обнаруживаются и сообщаются.
Метаданные можно вынести в `theme.json` рядом с `.css` — он приоритетнее блока `@theme`.

Схема: [`docs/theme.schema.json`](theme.schema.json).

---

## 6. Токены

Все значения задаются в `:root`. Полный список (43 токена из постановки + базовые):

### Базовые

| Токен | По умолчанию | Что задаёт |
|---|---|---|
| `--bg` | `#18181c` | фон холста и диалогов |
| `--sidebar` | `#121216` | панель навигации в диалогах |
| `--card` | `#212127` | карточки, меню |
| `--input` | `#2c2c33` | поля ввода |
| `--border` | `#3a3a42` | рамки |
| `--text` | `#eeeeef` | основной текст |
| `--text-muted` | `#9898a2` | второстепенный текст |
| `--accent` | `#60cdff` | акцент |
| `--danger` | `#c83e3e` | опасное действие |
| `--hover` / `--selected` | `#2c2c33` / `#303640` | наведение/выбор |
| `--radius` / `--plate-radius` | `7px` / `12px` | скругления |
| `--spacing` | `16px` | базовый отступ |
| `--title-font` / `--plate-height` | `10px` / `32px` | заголовок окна |
| `--window-border` / `--shadow` / `--opacity` | `1` / `1` / `255` | рамка, тени, прозрачность |

### Расширенный набор

| Токен | Назначение |
|---|---|
| `--accent-text` | текст на акцентном фоне |
| `--accent-hover` / `--accent-active` | акцент под курсором / нажатый |
| `--focus-ring` | кольцо фокуса (только `:focus-visible`) |
| `--link` | ссылки |
| `--selection-bg` / `--selection-text` | выделение текста |
| `--disabled` / `--disabled-opacity` | неактивные элементы |
| `--success` / `--warning` / `--error` / `--info` | семантика сообщений |
| `--window-border-color` | рамка окна на холсте |
| `--divider` | разделители |
| `--shadow-color` / `--shadow-blur` / `--backdrop-blur` | тени и размытие фона |
| `--menu-shadow` | тень контекстных меню |
| `--scrollbar-bg` / `--scrollbar-thumb` / `--scrollbar-thumb-hover` | прокрутка |
| `--tooltip-bg` / `--tooltip-text` | подсказки |
| `--badge-bg` / `--badge-text` | бейджи |
| `--progress-bg` / `--progress-fill` | прогресс |
| `--slider-track` / `--slider-thumb` | ползунки |
| `--checkbox-bg` / `--checkbox-check` | чекбоксы, переключатели |
| `--tab-bg` / `--tab-active-bg` | вкладки |
| `--icon-color` / `--icon-color-hover` | иконки |
| `--font-size-base` / `--font-size-small` | размеры шрифта |
| `--font-family` / `--font-family-mono` | семейство шрифта интерфейса и моноширинного (код) |
| `--font-size-title` / `--font-size-subheader` | размеры заголовков диалога и подзаголовка |
| `--font-weight-normal` / `--font-weight-semibold` / `--font-weight-bold` | насыщенность шрифта |
| `--title-height` | высота плашки заголовка диалога |
| `--line-height` / `--letter-spacing` | межстрочный и межбуквенный интервал |
| `--spacing-dense` / `--spacing-loose` | плотный/свободный ритм |
| `--transition-duration` / `--transition-easing` | длительность и кривая переходов |
| `--animation-speed` | скорость сглаживания наведения (1–20) |
| `--canvas-bg` / `--grid-color` / `--grid-width` / `--axis-color` / `--axis-width` | холст: фон, сетка, оси |
| `--grid-dot` / `--snap-guide` / `--marquee-fill` / `--marquee-radius` | сетка точками, линии прилипания, рамка выделения |
| `--hud-bg` / `--hud-text` | индикатор масштаба |
| `--minimap-bg` / `--minimap-widget` | миникарта |
| `--zone-title-bg` / `--file-label` / `--empty-hint` / `--empty-hint-title` | зоны, подписи файлов, подсказка пустого холста |
| `--wallpaper-image` / `--wallpaper-opacity` / `--wallpaper-blur` | обои из темы (`url("data:…")`) |

Устаревшие (работают, но предупреждают): `--panel`→`--sidebar`, `--foreground`→`--text`,
`--muted`→`--text-muted`, `--primary`→`--accent`, `--error-color`→`--error`,
`--radius-lg`→`--plate-radius`, `--shadow-strength`→`--shadow`, `--font-size`→`--font-size-base`,
`--spacing-normal`→`--spacing`, `--border-color`→`--window-border-color`.

---

## 7. DOM-карта классов

Стабильные классы назначаются элементам интерфейса. Таблица — из `Css/CssDom.cs` (единый источник
для кода и документации).

| Класс | Где | Примечание |
|---|---|---|
| `.canvas` | корневой холст | фон, сетка |
| `.canvas-grid` / `.canvas-axes` | сетка и оси | |
| `.wallpaper` | слой обоев | `background-image`, `data:`-URI |
| `.window` | окно на холсте | `data-state`, `data-window-id` |
| `.window-frame` | рамка превью | `border`, `box-shadow`, `:hover` |
| `.window-titlebar` | плашка заголовка | видна при наведении |
| `.window-title` | текст заголовка | `color`, `font-size` |
| `.window-button-close` | закрыть | |
| `.window-button-minimize` | свернуть | |
| `.window-button-open` | открыть | акцентный фон |
| `.window-button-pin` | закрепить | `:checked`, когда закреплено |
| `.window-grip` | угол ресайза | |
| `.widget` / `.widget-title` | виджет мода | `data-widget-id` |
| `.zone` / `.zone-title` | рабочая зона | `data-zone-id` |
| `.hud` | индикатор масштаба | |
| `.minimap` / `.minimap-viewport` | миникарта | |
| `.snap-guide` | линии прилипания | |
| `.paint-panel` / `.paint-tool` | панель рисования | |
| `.dialog` | модальные диалоги | |
| `.dialog-titlebar` / `.dialog-title` / `.dialog-footer` / `.dialog-body` | части диалога | |
| `.card` / `.header` | карточки и заголовки настроек | |
| `.button` + `.button-primary`/`.button-secondary`/`.button-danger` | кнопки | `data-kind` |
| `.tab` / `.tab-active` | вкладки | |
| `.menu` / `.menu-item` | меню | `menu-shadow` |
| `.tooltip` | подсказки | |
| `.badge` | бейджи | |
| `.progress` / `.progress-fill` | прогресс | |
| `.slider` / `.slider-track` / `.slider-thumb` | ползунки | |
| `.checkbox` / `.checkbox-box` / `.checkbox-check` | чекбоксы | |
| `.toggle` | переключатели | |
| `.text-input` / `.text-field` | поля ввода | `:focus`, `:focus-visible` |
| `.scrollbar` / `.scrollbar-thumb` | прокрутка | |
| `.list` / `.list-item` | списки, палитра команд | `:hover`, `:selected` |

Состояния-классы: `.is-hover`, `.is-selected`, `.is-active`, `.is-disabled`, `.is-focused`.

### data-атрибуты

| Атрибут | Значения | Где |
|---|---|---|
| `data-state` | `shown` \| `minimized` \| `foreground` | окно |
| `data-window-id` | `hwnd:<hex>` | окно |
| `data-kind` | `primary` \| `secondary` \| `danger` | кнопка |
| `data-widget-id` / `data-zone-id` | строка | виджет/зона |
| `data-theme` | `dark` \| `light` | корень |
| `data-reduced-motion` / `data-forced-colors` | `true` \| `false` | корень |

---

## 8. Состояния и `focus-visible`

Состояния приходят из событий контролов (`Css/CssStateBinder.cs`) и применяются по-настоящему:
диалоги вызывают `CssStateBinder.Track(форма)` в конце конструктора, поэтому стиль получает **каждый**
контрол, включая добавленные позже.

- `:hover` — `MouseEnter`/`MouseLeave`;
- `:active` — `MouseDown`/`MouseUp` (левая кнопка);
- `:disabled` — `EnabledChanged`;
- `:checked` — `CheckedChanged` у `CheckBox`/`RadioButton`, а также закреплённое окно и включённый `ToggleSwitch`;
- `:selected` — выбранное окно и строка списка;
- `:focus` — `Enter`/`Leave`;
- `:focus-visible` — **только** если фокус пришёл с клавиатуры (`KeyDown` до `Enter`).
  Клик мышью даёт `:focus`, но не `:focus-visible` — как в браузерах.

### Как это устроено

`Css/CssSkin.cs` — мост между темой и отрисовкой. Каждый элемент рисуется с классами из `CssDom`
и состоянием; значения берутся так:

```csharp
int radius = Css.CssSkin.Int("window window-frame", "border-radius", /*fallback*/ 8,
                             CssState.Hover, tag: "div", dataState: "shown");
Color bg = Css.CssSkin.Color("window window-titlebar", "background", Sx.CardDark, state);
```

Результат кэшируется по (тег, классы, состояние, `data-state`), поэтому каскад не считается заново
каждый кадр. Если тема не задаёт свойство — используется значение из `Sx` (плоские токены), так что
старые темы продолжают работать.

Проверка «тема реально влияет на пиксели» — `EndlessDesktop.exe --selftest-integration`.

---

## 9. Переходы, анимации, transform, filter

| Возможность | Статус |
|---|---|
| `transition: <prop> <dur> <easing>[, …]` | разбор и применение в кастомной отрисовке |
| `cubic-bezier(a,b,c,d)`, `ease*`, `linear` | да |
| `@keyframes` + `animation-name/duration/delay/iteration-count` | да, кастомная отрисовка |
| `transform: translate()/scale()/rotate()` | да, кастомная отрисовка |
| `filter: blur/brightness/contrast/saturate/grayscale/sepia/hue-rotate/opacity` | частично (в кастомной отрисовке) |
| `drag-shadow()` | не поддерживается — предупреждение |
| `backdrop-filter` / `--backdrop-blur` | через размытие фона панелей; для стандартных контролов — нет |

Все таймеры анимаций останавливаются вместе с владельцем: «висящих» таймеров нет.

---

## 10. Ограничения WinForms (честно)

Движок не эмулирует браузер. Для **стандартных** контролов (`Button`, `TextBox`, `CheckBox`,
`ListBox`, `TabControl`, …) WinForms позволяет менять только:

- `BackColor`, `ForeColor`, `Font` — применяются напрямую;
- всё остальное (`border-radius`, `box-shadow`, `transition`, `transform`, `filter`,
  `::before`/`::after`, `outline`) **не имитируется**: свойство попадает в список
  неподдерживаемых и не влияет на контрол.

Полная поддержка — только у кастомно-рисуемых элементов: холст, плашки окон, кнопки `RoundButton`,
`CloseButton`, `ModernTextBox`, `ToggleSwitch`, виджеты, HUD, миникарта, диалоги.

Что это значит на практике:

| Хочется | Реально |
|---|---|
| скруглённые кнопки в диалогах | да (`RoundButton` — кастомный) |
| `transition` для стандартного `TextBox` | нет; используйте `ModernTextBox` |
| `@keyframes` на плашке окна | да; на стандартном `CheckBox` — нет |
| `backdrop-filter` | частично: размытие фона панелей, не стекло поверх окон |
| `@media (min-width)` | рабочая область монитора (ширина экрана), а не окна |
| переменные внутри `@media` | да: применяются только при подходящем контексте |

### Что уже работает (после этапа 7)

| Возможность | Где |
|---|---|
| селекторы классов/id/атрибутов/псевдоклассов у окон, плашки, кнопок, grip | `Form1.Chrome.cs` через `CssSkin` |
| состояния `:hover`/`:focus`/`:focus-visible`/`:checked`/`:selected` | `CssStateBinder` + `CssSkin` |
| `.canvas`, `.canvas-grid`, `.canvas-axes`, `.hud`, `.minimap`, `.zone`, `.widget` | `Form1.Render.cs` |
| `scrollbar-width`, `scrollbar-min-thumb` на `.scrollbar` | `UiKit.CustomScrollPanel` |
| `.dialog` (радиус окна), `.card`-контролы, `.button*`, `.text-input` | `DialogHelpers.cs`, `UiKit.cs`, `TextField.cs` |
| `--font-family` и роли типографики (`--font-size-base`, `--title-height`) | `Sx.RebuildFonts()` |
| `--transition-duration` (появление окон/диалогов), `--animation-speed` | `Form1.Chrome.cs`, `DialogHelpers.cs` |
| обои из темы (`--wallpaper-image: url("data:…")`) | `Form1.Render.cs` |

### Чего всё ещё нет

- редактора темы в Настройках (тема правится в `.css` руками, live-reload работает);
- структурных псевдоклассов (`:nth-child`/`:first-child`/`:last-child` для `.list-item` и т.п.) —
  движок их распознаёт, но DOM-классы им не присваиваются; для списков используйте `[data-*]`-атрибуты;
- комбинаторов потомков (`.card .title`) — применён самый правый селектор, линтер предупреждает;
- `@keyframes`/`transform`/`filter` в рантайме (парсер и кривые есть, применение — только в кастомной
  отрисовке и пока не подключено к плашке окна);
- стилизации содержимого превью окон — его рисует DWM;
- токенов текстов интерфейса (`--text-*`).

---

## 11. Пример темы

Минимальная рабочая тема:

```css
:root {
  --bg: #0f1218;
  --card: #171c24;
  --text: #e8ecf4;
  --accent: #7ee0ff;
  --accent-text: #08131a;
  --radius: 8px;
}

.window-button-close { background: var(--danger); color: #fff; }
.window-frame { border-radius: 12px; }
.window-frame:hover { border-color: var(--accent); }
.window-titlebar:hover { background: color-mix(in srgb, var(--card), white 6%); }
.text-input:focus-visible { outline-color: var(--focus-ring); }
```

Полный пример со всеми токенами, медиазапросами и состояниями: [`themes/example.css`](../themes/example.css).

---

## 12. Проверка без запуска интерфейса

```powershell
EndlessDesktop.exe --selftest-css        # парсер, значения, линтер, контраст
EndlessDesktop.exe --selftest-theme      # файлы тем, @import, extends, live-reload
EndlessDesktop.exe --selftest-selectors  # селекторы, состояния, @media, transition
EndlessDesktop.exe --selftest-tokens     # полнота набора токенов
EndlessDesktop.exe --selftest-invariants # инварианты холста (зум, размеры, раскладка)
EndlessDesktop.exe --selftest-dialogs    # все диалоги создаются и рисуются
```
