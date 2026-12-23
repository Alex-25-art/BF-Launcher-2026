# BF-Portable 2026 Launcher — документация проекта

Десктопный лаунчер для портативной сборки **BF-Portable 2026** (Battlefield 3, Battlefield 4, Battlefield Hardline, Bad Company 2 и Battlelog). Управляет стендом (MySQL, Apache, BlazeServer, эмулятор BC2), игровыми серверами, бот-модами, настройками серверов, RCON и MapList, клиентскими файлами, диагностикой и историей настроек.

- C# 12, .NET 8, Avalonia 12.1.6; публикация self-contained для Windows x64.
- Текущая версия: `0.15.0-beta` (файл `VERSION` — единственный источник версии).
- Исполняемые файлы: `BF-Portable-2026-Launcher.exe` (GUI 2026) и `bf-launcher-cli.exe` (общий CLI).

## Расположение

| Что | Путь |
| --- | --- |
| Исходники (git-репозиторий) | `C:\BF-portableProekt\BF-Launcher-2026` |
| Портативник 2026 | `C:\BF-Portable2026\BF-Portable-Launcher` |
| Сборка BF-Portable 2026 (данные, серверы, XAMPP) | `C:\BF-Portable2026` |
| Бэкапы исходников | `C:\BF-portableProekt\backups` |
| Настройки и логи лаунчера на ПК | `%LOCALAPPDATA%\BF-Launcher-2026` |

В `%LOCALAPPDATA%\BF-Launcher-2026`: `settings.json`, `settings.backup.json`, `launcher.log`, `launcher.old.log`.

## Состав репозитория

```
BF-Launcher-2026/
├── VERSION                    единственный источник версии
├── Directory.Build.props      net8.0, C# 12, Version из VERSION
├── BF-Launcher.sln
├── CHANGELOG.md               что изменилось по версиям
├── docs/
│   ├── launch-guide-ru.md     пользовательское руководство (RU)
│   ├── launch-guide-en.md     пользовательское руководство (EN)
│   ├── launch-guide.html      HTML-версия руководства
│   ├── JOURNAL.md             журнал работ проекта
│   └── PLAN.md                отложенный план (бэклог)
├── src/
│   ├── Launcher.Core/         вся логика без UI
│   ├── Launcher.Gui/          общий Avalonia-GUI (MainWindow.axaml(.cs), окна, Assets)
│   ├── Launcher.Gui.2026/     csproj-обёртка → BF-Portable-2026-Launcher.exe
│   └── Launcher.Cli/          bf-launcher-cli.exe
├── tests/
│   ├── botstest/              проверки BotMod, настроек, LogLevels, ToastWindowEffects, конфликтов портов и fake-RCON (134 проверки)
│   └── transfertest/          экспорт/импорт настроек, версий обновлений (45 проверок)
└── tools/
    └── backup.ps1             резервный копий исходников и портативника 2026
```

Ключевые файлы `Launcher.Core`: `RconControlService.cs`, `FrostbiteRcon.cs`, `MapListService.cs`, `BotModCatalog.cs`, `BotModInstaller.cs`, `BotSettingsService.cs`, `ClientFilesService.cs`, `ServerSettings.cs`, `ServiceManager.cs`, `SettingsStore.cs`, `SettingsTransferService.cs`, `SettingsBackupService.cs`, `DiagnosticsService.cs`, `LogLevels.cs`, `Localization.cs` и `Localization.{Ru,En,Cs,Fr,De,Cn,Es}.cs`.

Команды CLI (`bf-launcher-cli.exe --help`): `detect`, `status`, `check`, `apply`, `report`, `start`, `start-all`, `start-stand`, `start-servers`, `stop`, `stop-all`, `stop-stand`, `stop-servers`, `restart`, `settings-get`, `settings-export`, `settings-import`, `rcon`, `backups`, `restore-backup`, `clients-check`, `clients-copy`, `selftest`.

## Требования

- Windows x64, .NET 8 SDK (`dotnet`).
- Visual Studio не требуется: проект собирается через `dotnet build` / `dotnet publish`.

## Сборка

```powershell
dotnet build "C:\BF-portableProekt\BF-Launcher-2026\BF-Launcher.sln" -c Release
```

## Публикация в портативник

Перед публикацией закройте запущенные `BF-Portable-2026-Launcher.exe` (и `bf-launcher-cli.exe`), иначе занятые файлы не перезапишутся.

```powershell
$root = "C:\BF-portableProekt\BF-Launcher-2026"
dotnet publish "$root\src\Launcher.Gui.2026\Launcher.Gui.2026.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "C:\BF-Portable2026\BF-Portable-Launcher"
dotnet publish "$root\src\Launcher.Cli\Launcher.Cli.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "C:\BF-Portable2026\BF-Portable-Launcher"
```

Публикация не копирует документацию: после неё вручную обновите в портативнике `README.txt` (строка «Версия» и блок «Что нового в X») и `docs\launch-guide*`.

Проверка после публикации: запустить `BF-Portable-2026-Launcher.exe` — заголовок окна должен показывать «Бета X». Живые проверки RCON/MapList — на тестовом `bf4-bots`.

## Тесты

```powershell
dotnet run --project "C:\BF-portableProekt\BF-Launcher-2026\tests\botstest\botstest.csproj" -c Release
dotnet run --project "C:\BF-portableProekt\BF-Launcher-2026\tests\transfertest\transfertest.csproj" -c Release
```

Ожидаемый результат: `TOTAL pass=134 fail=0` и `TOTAL pass=45 fail=0`. Тесты работают на временных копиях и fake-RCON-сервере; часть проверок читает реальные файлы `C:\BF-Portable2026`.

## Правила версионирования и релиза

1. Любое заметное изменение — новая версия в `VERSION` (формат `X.Y.Z-beta`; например, `0.11.0-beta` → `0.11.1-beta` или `0.12.0-beta`). `Directory.Build.props` подставляет версию в сборку; окно показывает «Бета X».
2. Обновить `CHANGELOG.md` и запись в `docs\JOURNAL.md`.
3. При публикации — обновить `README.txt` в портативнике (строка «Версия» и «Что нового в X»).
4. Сделать бэкап (см. ниже): перед изменениями — снимок предыдущего состояния, после публикации — снимок новой версии.
5. Git-коммит и тег релиза `vX.Y.Z-beta` (например, `v0.11.1-beta`).

## Соглашения по коду и UI

- UI-строки — только в `src\Launcher.Core\Localization.*.cs` (Ru, En, Cs, Fr, De, Cn, Es); новый ключ добавляется сразу во все 7 файлов. Файлы локализации — UTF-8 без BOM, переводы со строками LF.
- Avalonia-разметка и обработчики — в `src\Launcher.Gui` (`MainWindow.axaml`, `MainWindow.axaml.cs`, `ServerSettingsWindow.cs`, `ToastWindow.cs`). Обёртка `Launcher.Gui.2026` содержит только csproj и ссылается на файлы `Launcher.Gui`.
- `Launcher.Core` не зависит от Avalonia.
- Комментарии в коде без необходимости не добавлять; стиль — как в соседнем коде.
- После изменений — собрать, прогнать `botstest` и `transfertest`, а для RCON/MapList/UI выполнить живую проверку.
- Пароли и служебные значения в логи не писать (см. `LogMasker.cs`).

## Документация, журнал и правила ведения

- `README.md` (этот файл) — точка входа для разработчика: структура, сборка, публикация, процессы.
- `CHANGELOG.md` — история изменений по версиям (для пользователей и релизов).
- `docs\JOURNAL.md` — журнал работ: дата, версия, что сделано, как проверено, решения, что осталось. Запись обязательна для каждой значимой сессии или изменения.
- `docs\PLAN.md` — отложенный план (бэклог): что осталось и ждёт своей очереди.
- `docs\launch-guide-*.md` — пользовательская инструкция; HTML-версия `launch-guide.html` пересобирается инструментом MultiTool (`regen-html-guide.py`, в репозиторий не входит).
- `README.txt` в портативнике — то, что видит пользователь.

Порядок работы над изменением: запись в `docs\JOURNAL.md` → код → тесты → (если нужно) публикация → `CHANGELOG.md` и `README.txt` → бэкап → git-коммит.

## Git

- Репозиторий: `C:\BF-portableProekt\BF-Launcher-2026`, ветка `main`; удалённых репозиториев нет.
- Игнорируются: `**/bin/`, `**/obj/`, `.vs/`, `*.user`, `*.suo`, `docs/.office-verify/`.
- Строки: `.gitattributes` — `* text=auto eol=lf` (рабочие файлы и репозиторий в LF, в том числе локализация).
- В `PATH` на этом ПК `git` отсутствует; используется git из Visual Studio: `C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe`.
- Глобальная git-конфигурация на этом ПК не задана; коммиты созданы с локальным автором `BF-Portable Dev <dev@bf-portable.local>` (через `git -c user.name=... -c user.email=...`). Если нужен свой автор — задать `git config user.name` и `git config user.email`.
- Сообщения коммитов — на русском, кратко по смыслу («Исправлено: …», «Добавлено: …»). Один коммит — одно логическое изменение.
- Релизы помечаются тегами `v<версия>` (например, `v0.15.0-beta`).

## Бэкапы

Скрипт: `tools\backup.ps1`. По умолчанию версия берётся из `VERSION`, дата — текущая, назначение — `C:\BF-portableProekt\backups`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "C:\BF-portableProekt\BF-Launcher-2026\tools\backup.ps1"
```

Что сохраняется:
- `BF-Launcher-src-<yyyyMMdd>-<версия>` — исходники из `C:\BF-portableProekt\BF-Launcher-2026` без `bin`, `obj`, `.git`, `.vs`, `docs\.office-verify`;
- `BF-Portable-Launcher-2026-<yyyyMMdd>-<версия>` — содержимое одноимённой папки портативника (примерно 200 МБ).

Если папка с таким именем уже есть, скрипт добавит суффикс `-2`, `-3` и так далее. Лаунчеры перед бэкапом портативника лучше закрыть.

Когда делать бэкап:
- перед крупными изменениями — снимок стабильной версии;
- после публикации новой версии — снимок релиза;
- при правке только исходников или документации — с `-SkipPortables`.

Параметры скрипта:
- `-Version <строка>` — переопределить версию в имени папок;
- `-Destination <путь>` — другая папка для бэкапов;
- `-SkipSource`, `-SkipPortables` — пропустить часть;
- `-SourceRoot`, `-Portable2026` — нестандартные пути.

Дополнительно сам лаунчер при правке конфигов делает `.launcher-bak` рядом с файлом и снимки истории настроек в `.launcher-backups` — это пользовательские резервные копии, к релизным бэкапам они не относятся.

## Известные ограничения (0.15.0-beta)

- Боты BotMod (BF4) не адресуются админ-командами `admin.killPlayer` и `admin.kickPlayer`: сервер отвечает `InvalidPlayerName` (`BotModCore.dll` перехватывает только `admin.eventsEnabled`, `admin.password`, `admin.say`). `banList.add name … perm` работает как фильтр имён: запись попадает в `BanList.txt`, бот остаётся на сервере.
- «Перезапустить раунд», «Следующая карта» и «Завершить раунд» проверены на живом BF4-сервере. «Завершить раунд»: BF4 отвечает `UnableToEndRound`, но раунд завершается (`ROUND OVER! Winning team is 1`) — лаунчер сверяет тикеты команд и показывает «Раунд завершён.»; если раунд ещё в прологе — сообщение `UnableToEndRound` с пояснением. Смена пароля RCON (применяется сразу, старый пароль перестает работать), drag&drop MapList, клик и убийство живого игрока проверены вживую (0.13.1–0.14.0-beta).
- Переносимость портативников (DLL debug CRT/CRT в `C:\BF-Portable2026`) — вне репозитория: это файлы портативника и среды, а не исходников.
