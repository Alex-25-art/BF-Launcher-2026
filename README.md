# BF-Portable Launcher — документация проекта

Десктопный лаунчер для портативных сборок **BF-Portable 2026** (Battlefield 3, Battlefield 4, Battlefield Hardline, Bad Company 2 и Battlelog) и **BF-Portable 2025**. Управляет стендом (MySQL, Apache, BlazeServer, эмуляторы BC2/BF3), игровыми серверами, бот-модами, настройками серверов, RCON и MapList, клиентскими файлами, диагностикой и историей настроек.

- Стек: C# 12, .NET 8, Avalonia 12.1.6; публикация self-contained для Windows x64.
- Текущая версия: `0.17.2-beta` (файл `VERSION` — единственный источник версии).
- Исполняемые файлы: `BF-Portable-2026-Launcher.exe`, `BF-Portable-2025-Launcher.exe` (общий GUI-код, разные обёртки) и общий консольный `bf-launcher-cli.exe`.

## Расположение

| Что | Путь |
| --- | --- |
| Исходники (git-репозиторий) | `C:\BF-portableProekt\BF-Launcher` |
| Портативник 2026 | `C:\BF-Portable2026\BF-Portable-Launcher` |
| Портативник 2025 | `C:\BF-Portable2025\BF-Portable-Launcher` |
| Сборки BF-Portable (данные, серверы, XAMPP) | `C:\BF-Portable2026`, `C:\BF-Portable2025` |
| Бэкапы исходников и портативников | `C:\BF-portableProekt\backups` |
| Настройки и логи лаунчера на ПК | `%LOCALAPPDATA%\BF-Launcher-2026`, `%LOCALAPPDATA%\BF-Launcher-2025` |

В `%LOCALAPPDATA%\BF-Launcher-*`: `settings.json`, `settings.backup.json`, `launcher.log`, `launcher.old.log`.

## Состав репозитория

```
BF-Launcher/
├─ VERSION                    единственный источник версии
├─ Directory.Build.props      net8.0, C# 12, Version из VERSION
├─ BF-Launcher.sln
├─ CHANGELOG.md               что изменилось по версиям
├─ docs/
│  ├─ launch-guide-*.md       пользовательские руководства (RU/EN, 2025/2026)
│  ├─ launch-guide.html       HTML-версия руководства
│  └─ JOURNAL.md              журнал проекта
├─ src/
│  ├─ Launcher.Core/          вся логика без UI
│  ├─ Launcher.Gui/           общий Avalonia-GUI (MainWindow.axaml(.cs), окна, Assets)
│  ├─ Launcher.Gui.2026/      csproj-обёртка → BF-Portable-2026-Launcher.exe
│  ├─ Launcher.Gui.2025/      csproj-обёртка → BF-Portable-2025-Launcher.exe
│  └─ Launcher.Cli/           bf-launcher-cli.exe
├─ tests/
│  ├─ botstest/               проверки BotMod, настроек, пресетов запуска, LogLevels, ToastWindowEffects, конфликтов портов и fake-RCON (184 проверки)
│  └─ transfertest/           экспорт/импорт настроек, версии обновлений (50 проверок)
└─ tools/
   └─ backup.ps1              бэкап исходников и портативников
```

Ключевые файлы `Launcher.Core`: `RconControlService.cs`, `FrostbiteRcon.cs`, `MapListService.cs`, `BotModCatalog.cs`, `BotModInstaller.cs`, `BotSettingsService.cs`, `ClientFilesService.cs`, `ServerSettings.cs`, `ServiceManager.cs`, `LaunchPresetService.cs`, `SettingsStore.cs`, `SettingsTransferService.cs`, `SettingsBackupService.cs`, `DiagnosticsService.cs`, `LogLevels.cs`, `Localization.cs` и `Localization.{Ru,En,Cs,Fr,De,Cn,Es}.cs`.

Команды CLI (`bf-launcher-cli.exe --help`): `detect`, `status`, `check`, `apply`, `report`, `start`, `start-all`, `start-stand`, `start-servers`, `presets`, `preset-start`, `preset-stop`, `stop`, `stop-all`, `stop-stand`, `stop-servers`, `restart`, `settings-get`, `settings-export`, `settings-import`, `rcon`, `backups`, `restore-backup`, `clients-check`, `clients-copy`, `selftest`.

## Требования

- Windows x64, .NET 8 SDK (`dotnet`).
- Visual Studio не требуется: проект собирается через `dotnet build` / `dotnet publish`.

## Сборка

```powershell
dotnet build "C:\BF-portableProekt\BF-Launcher\BF-Launcher.sln" -c Release
```

## Публикация в портативники

Перед публикацией закрыть запущенные `BF-Portable-*-Launcher.exe` (и `bf-launcher-cli.exe`), иначе занятые файлы не перезапишутся.

```powershell
$root = "C:\BF-portableProekt\BF-Launcher"
dotnet publish "$root\src\Launcher.Gui.2026\Launcher.Gui.2026.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "C:\BF-Portable2026\BF-Portable-Launcher"
dotnet publish "$root\src\Launcher.Gui.2025\Launcher.Gui.2025.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "C:\BF-Portable2025\BF-Portable-Launcher"
dotnet publish "$root\src\Launcher.Cli\Launcher.Cli.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "C:\BF-Portable2026\BF-Portable-Launcher"
dotnet publish "$root\src\Launcher.Cli\Launcher.Cli.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "C:\BF-Portable2025\BF-Portable-Launcher"
```

Публикация не копирует документацию: после неё вручную обновить в обоих портативниках `README.txt` (строка «Версия» и блок «Что нового в X») и `docs\launch-guide*`.

Проверка после публикации: запустить `BF-Portable-2026-Launcher.exe` и `BF-Portable-2025-Launcher.exe` — заголовок окна должен показывать «Бета X». Живые проверки RCON/MapList — на тестовом `bf4-bots`.

## Тесты

```powershell
dotnet run --project "C:\BF-portableProekt\BF-Launcher\tests\botstest\botstest.csproj" -c Release
dotnet run --project "C:\BF-portableProekt\BF-Launcher\tests\transfertest\transfertest.csproj" -c Release
```

Ожидаемый результат: `TOTAL pass=184 fail=0` и `TOTAL pass=50 fail=0`. Тесты работают на временных копиях и fake-RCON-сервере; часть проверок читает реальные файлы `C:\BF-Portable2026`.

## Правила версионирования и релиза

1. Любое заметное изменение — новая версия в `VERSION` (формат `X.Y.Z-beta`; например, `0.11.0-beta` → `0.11.1-beta` или `0.12.0-beta`). `Directory.Build.props` подставляет версию в сборку; окно показывает «Бета X».
2. Обновить `CHANGELOG.md` и запись в `docs\JOURNAL.md`.
3. При публикации — обновить `README.txt` в обоих портативниках (строка «Версия» и «Что нового в X»).
4. Сделать бэкап (см. ниже): перед изменениями — снимок предыдущего состояния, после публикации — снимок новой версии.
5. Git-коммит и тег релиза `vX.Y.Z-beta` (например, `v0.11.1-beta`).

## Соглашения по коду и UI

- UI-строки — только в `src\Launcher.Core\Localization.*.cs` (Ru, En, Cs, Fr, De, Cn, Es); новый ключ добавляется сразу во все 7 языков. Новые блоки строк допускается добавлять в `Localization.Extra.cs` (все 7 языков, через `AddExtra`). Файлы локализации — UTF-8 без BOM, переводы строк LF.
- Avalonia-разметка и обработчики — в `src\Launcher.Gui` (`MainWindow.axaml`, `MainWindow.axaml.cs`, `ServerSettingsWindow.cs`, `LaunchPresetWindow.cs`, `ToastWindow.cs`). Обёртки `Launcher.Gui.2026` / `Launcher.Gui.2025` содержат только csproj и ссылаются на файлы `Launcher.Gui`.
- `Launcher.Core` не зависит от Avalonia.
- Комментарии в коде без необходимости не добавлять; стиль — как в соседнем коде.
- После изменений — собрать, прогнать `botstest` и `transfertest`, а для RCON/MapList/UI выполнить живую проверку.
- Пароли и служебные значения в логи не писать (см. `LogMasker.cs`).

## Документация, журнал и правила ведения

- `README.md` (этот файл) — точка входа для разработчика: структура, сборка, публикация, процессы.
- `CHANGELOG.md` — история изменений по версиям (для пользователей и релизов).
- `docs\JOURNAL.md` — журнал работ: дата, версия, что сделано, как проверено, решения, что осталось. Запись обязательна для каждой значимой сессии или изменения.
- `docs\PLAN.md` — отложенный план (бэклог): что осталось и ждёт своей очереди.
- `docs\launch-guide-*.md` — пользовательская инструкция (RU/EN, варианты 2025/2026); HTML-версия `launch-guide.html` пересобирается инструментом MultiTool (`regen-html-guide.py`, в репозиторий не входит).
- `README.txt` в портативниках — то, что видит пользователь.

Порядок работы над изменением: запись в `docs\JOURNAL.md` → код → тесты → (если нужно) публикация → `CHANGELOG.md` и `README.txt` → бэкап → git-коммит.

## Git

- Репозиторий: `C:\BF-portableProekt\BF-Launcher`, ветка `main`; удалённых репозиториев нет.
- Игнорируются: `**/bin/`, `**/obj/`, `.vs/`, `*.user`, `*.suo`, `docs/.office-verify/`.
- Строки: `.gitattributes` — `* text=auto eol=lf` (рабочие файлы и репозиторий в LF, в том числе локализация).
- В `PATH` на этом ПК `git` отсутствует; используется git из Visual Studio: `C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe`.
- Глобальная git-конфигурация на этом ПК не задана; коммиты созданы с локальным автором `BF-Portable Dev <dev@bf-portable.local>` (через `git -c user.name=... -c user.email=...`). Если нужен свой автор — задать `git config user.name` и `git config user.email`.
- Сообщения коммитов — на русском, кратко по смыслу («Исправлено: …», «Добавлено: …»). Один коммит — одно логическое изменение.
- Релизы помечаются тегами `v<версия>` (например, `v0.11.1-beta`).

## Бэкапы

Скрипт: `tools\backup.ps1`. По умолчанию версия берётся из `VERSION`, дата — текущая, назначение — `C:\BF-portableProekt\backups`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "C:\BF-portableProekt\BF-Launcher\tools\backup.ps1"
```

Что сохраняется:
- `BF-Launcher-src-<yyyyMMdd>-<версия>` — исходники из `C:\BF-portableProekt\BF-Launcher` без `bin`, `obj`, `.git`, `.vs`, `docs\.office-verify`;
- `BF-Portable-Launcher-2026-<yyyyMMdd>-<версия>` и `BF-Portable-Launcher-2025-<yyyyMMdd>-<версия>` — содержимое одноимённых папок портативников (примерно 200 МБ каждая).

Если папка с таким именем уже есть, скрипт добавит суффикс `-2`, `-3` и так далее. Лаунчеры перед бэкапом портативников лучше закрыть.

Когда делать бэкап:
- перед крупными изменениями — снимок стабильной версии;
- после публикации новой версии — снимок релиза;
- при правке только исходников или документации — с `-SkipPortables`.

Параметры скрипта:
- `-Version <строка>` — переопределить версию в имени папок;
- `-Destination <путь>` — другая папка для бэкапов;
- `-SkipSource`, `-SkipPortables` — пропустить часть;
- `-SourceRoot`, `-Portable2026`, `-Portable2025` — нестандартные пути.

Дополнительно сам лаунчер при правке конфигов делает `.launcher-bak` рядом с файлом и снимки истории настроек в `.launcher-backups` — это пользовательские резервные копии, к релизным бэкапам они не относятся.

## Известные ограничения (0.17.2-beta)

- Клиенты BF3, BF4 и BF Hardline, обновлённые EA 10.12.2026 и позже, несовместимы с клиентскими файлами сборки (`BFUlauncher`, `dinput8.dll`, `Core\winhttp.dll`): поддерживаются версии клиентов до обновления от 10 декабря 2026 года. Обновление от 10.12.2026 не затрагивает BC2 (BC2LAN) и MOHW.
- Боты BotMod (BF4) не адресуются админ-командами `admin.killPlayer` и `admin.kickPlayer`: сервер отвечает `InvalidPlayerName` (`BotModCore.dll` перехватывает только `admin.eventsEnabled`, `admin.password`, `admin.say`). `banList.add name … perm` работает как фильтр имён: запись попадает в `BanList.txt`, бот остаётся на сервере.
- «Перезапустить раунд», «Следующая карта» и «Завершить раунд» проверены на живом BF4-сервере. «Завершить раунд»: BF4 отвечает `UnableToEndRound`, но раунд завершается (`ROUND OVER! Winning team is 1`) — лаунчер сверяет тикеты команд и показывает «Раунд завершён.»; если раунд ещё в прогреве — сообщение `UnableToEndRound` с пояснением. Смена пароля RCON (применяется сразу, старый пароль перестаёт работать), drag&drop MapList, кик и убийство живого игрока проверены вживую (0.13.1–0.14.0-beta).
- Переносимость портативников (DLL debug CRT/CRT в `C:\BF-Portable2026` и `C:\BF-Portable2025`, набор `C:\Users\Admin\Desktop\Fix`) — вне репозитория: это файлы портативников и среды, а не исходников.
