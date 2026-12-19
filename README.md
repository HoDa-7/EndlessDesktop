# EndlessDesktop

Бесплатный столхол-канди для Windows: свободное перемещение окон по холсту, виджеты,
система модов (C# через Roslyn) и внешняя CSS-темизация интерфейса — всё без перезапуска.

## Возможности

- **Свободный холст.** Окна перемещаются куда угодно, якорятся (snap), сворачиваются в плашки;
  холст — сетка с осями, миникарта, HUD, зум.
- **Виджеты и моды.** C#-моды загружаются из `%AppData%\EndlessDesktop\mods` через Roslyn-скриптинг
  вне UI-потока, с таймаутом, анализом риска, sha256-проверкой и откатом при неудачном запуске.
- **CSS-темизация.** Внешний вид (окна, холст, панели, диалоги, контролы, виджеты) настраивается
  обычным CSS-файлом в `%AppData%\EndlessDesktop\themes\<имя>.css`. Тема применяется на лету:
  сохранили файл — интерфейс перерисовался. Поддерживаются селекторы, псевдоклассы состояний
  (`:hover`, `:checked`, `:disabled`), `@media`, каскад со специфичностью и `!important`,
  токены `--color-*`, шрифты, палитры.
- **Магазин модов.** Каталог на статическом `index.json` (репозиторий
  [EndlessDesktop-Marketplace](../EndlessDesktop-Marketplace)): поиск, установка, sha256-хеш,
  реестр установленных, обновление.
- **Инструменты.** Рисунок по холсту (палитра, толшина, undo/redo), блокнот, калькулятор,
  чек-лист, таймер, системный монитор, погода, часы.

## Сборка

.NET 8 SDK, Windows:

```powershell
dotnet build -c Release
```

Зависимости (подтягиваются автоматически): `LibreHardwareMonitorLib`, `Microsoft.CodeAnalysis.CSharp.Scripting`.

## Self-тесты

Встроенная проверка без UI-обвязки (выход 0 = успех):

```powershell
bin\Release\net8.0-windows\EndlessDesktop.exe --selftest-css
bin\Release\net8.0-windows\EndlessDesktop.exe --selftest-theme
bin\Release\net8.0-windows\EndlessDesktop.exe --selftest-selectors
bin\Release\net8.0-windows\EndlessDesktop.exe --selftest-tokens
bin\Release\net8.0-windows\EndlessDesktop.exe --selftest-docs
bin\Release\net8.0-windows\EndlessDesktop.exe --selftest-invariants
bin\Release\net8.0-windows\EndlessDesktop.exe --selftest-integration
bin\Release\net8.0-windows\EndlessDesktop.exe --selftest-dialogs
```

Какие инварианты проверяются — в [`SelfTest.cs`](SelfTest.cs): движок CSS (разбор, каскад,
токены), загрузка темы и live-reload, рендер-путь (тема меняет пиксели кадра), диалоги,
документация. CI (GitHub Actions) прогоняет их на каждый push.

## Документация

- [`docs/theming.md`](docs/theming.md) — что поддерживает CSS-движок, примеры, диагностика.
- [`docs/theme.schema.json`](docs/theme.schema.json) — схема метаданных темы.
- [`themes/example.css`](themes/example.css) — пример темы.
- [`docs/customization-gaps.md`](docs/customization-gaps.md) — аудит кастомизации.

## Структура

```
EndlessDesktop/
  Form1.*.cs        — формы и partial-классы (canvas, paint, chrome, input, menus)
  Css/              — CSS-движок: парсер, селекторы, каскад, токены, live-reload, мост CssSkin
  ModLoader.cs      — загрузка/проверка модов (GuardedMod, ModGuard)
  MarketplaceClient.cs — сеть магазина (каталог, sha256, кэш, реестр)
  SelfTest.cs       — все self-тесты приложения
  mods/             — встроенные примеры модов
  themes/           — пример темы
```

## Лицензия

Проект распространяется как есть; см. [`docs/theming.md`](docs/theming.md) для деталей темизации.