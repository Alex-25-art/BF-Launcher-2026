# Журнал проекта BF-Portable Launcher

Хронология работ и решений. Новые записи добавляются в конец файла. Формат: дата, версия или тема, что сделано, проверка, решения и что осталось. Правила ведения — в `README.md` (раздел «Документация, журнал и правила»).

## 2026-12-22 · 0.9.0-beta
- «Настройки» → экспорт/импорт настроек (JSON): подтверждение перед импортом, `settings.before-import.json`, `settings.backup.json`.
- Журнал: поиск по строкам, «Копировать», «Открыть файл» (у сервера — его последний лог).
- «Проверить обновления» бот-модов предлагает только более новые версии.
- Бэкапы: `BF-Launcher-src-20261222-0.9.0-beta`, `BF-Portable-Launcher-2026-20261222-0.9.0-beta`, `BF-Portable-Launcher-2025-20261222-0.9.0-beta`.

## 2026-12-22 · 0.10.0-beta
- «Настроить» → «Настройки ботов»: BC2 — `phoenix.ini`, BF3 — `enhanced_<порт>.ini`, Hardline — `Thugbot.ini`; бэкапы `.launcher-bak` и снимки истории.
- Раздел «RCON и карты»: состояние сервера, кнопки «Следующая карта» / «Перезапустить раунд» / «Завершить раунд», список игроков.
- Редактор MapList: названия карт и режимов, добавление, «Выше/Ниже», «Убрать», «Сделать следующей», «Запустить сейчас».
- Бэкапы: `BF-Launcher-src-20261222-0.10.0-beta`, `BF-Portable-Launcher-2026-20261222-0.10.0-beta`, `BF-Portable-Launcher-2025-20261222-0.10.0-beta`.

## 2026-12-22 · 0.11.0-beta
- «RCON и карты»: автообновление раз в 7 с, время обновления, уведомление «Карта сменилась». Внешнее изменение MapList: перечитать и применить `mapList.load` на запущенном сервере.
- Редактор MapList: номера слотов, drag&drop, «Дублировать», «−»/«+» для раундов, отметки «• сейчас» / «→ следующая», выбор следующей карты по индексу без запуска.
- Быстрые команды RCON: `admin.say`, `admin.kickPlayer`, `banList.add name … perm` + `banList.save` (с подтверждением), `admin.killPlayer`, `mapList.runNextRound`, `mapList.load`, `mapList.save`, смена пароля RCON (`admin.password` + `Startup.txt` и батник).
- Бэкапы 0.11.0-beta сделаны 23.12 перед исправлениями: `…-20261223-0.11.0-beta`.

## 2026-12-23 · Живая проверка 0.11.0 и релиз 0.11.1-beta
- Проверка на тестовом `bf4-bots` (34 бота): внешнее изменение MapList, маркеры ротации, «Сделать следующей», «Запустить сейчас», быстрые команды RCON.
- Найдено и исправлено:
  - внешнее изменение MapList при запущенном бот-сервере давало «сервер остановлен» (бот-сервер и обычный делят RCON-порт 47800) → добавлен `IsRconServerRunning(def)`: учитывает любой сервис профиля с тем же RCON-хостом и портом в состоянии Running (`CheckMapListDiskChangeAsync`, `OnRconChangePasswordClick`);
  - после `mapList.save` через 7 с срабатывало ложное «Файл MapList изменён на диске…» → `OnRconMapSaveClick` при успехе вызывает `RefreshRconMapList()` и обновляет `_mapListDiskStamp`.
- `VERSION` → `0.11.1-beta`; обновлены `README.txt` в обоих портативниках; опубликованы GUI (2026, 2025) и CLI.
- Живая проверка 0.11.1: внешнее изменение — «…перечитан и применён на сервере (mapList.load)», маркеры и ротация верны; «Сделать следующей» и «Запустить сейчас»; `mapList.load` / `mapList.save` из quick-кнопок без ложных срабатываний; бан — диалог подтверждения, `BanList.txt` 98 байт, `banList.list` видит запись, затем `banList.clear` + `banList.save` (файл снова 0 байт; `banList.remove 0` → `InvalidArguments`).
- Ограничение BotMod (подтверждено сырым RCON-клиентом): `admin.killPlayer` и `admin.kickPlayer` для ботов → `InvalidPlayerName`; `BotModCore.dll` содержит только хуки `admin.eventsEnabled`, `admin.password`, `admin.say`. Лаунчер корректно показывает ответ сервера.
- Тесты: `botstest` 95/95, `transfertest` 45/45.
- Уборка: `MapList.txt` восстановлен (29 байт), `BanList.txt` 0 байт, `bf4-bots` остановлен через UI (`admin.shutDown`), лаунчер закрыт, новых `.launcher-bak` / `.launcher-backups` нет.
- Вне репозитория: в портативники добавлены недостающие CRT/Debug CRT DLL (2026 — 15 файлов, 2025 — 8 файлов; набор для друга — `C:\Users\Admin\Desktop\Fix`).
- Осталось: живая проверка «Следующая карта» / «Перезапустить раунд» / «Завершить раунд», смены пароля RCON, drag&drop MapList; кик и убийство живого игрока; при желании — подсказка в UI о BotMod-ботах.

## 2026-12-23 · Документация, git, бэкапы
- Добавлены: `README.md`, `CHANGELOG.md`, `docs/JOURNAL.md`, `tools/backup.ps1`, `.gitignore`.
- Тесты `botstest` и `transfertest` скопированы из `%TEMP%\gigatool` в `tests/` (ссылки на `Launcher.Core` — относительные), прогнаны из репозитория: 95/95 и 45/45.
- Инициализирован git-репозиторий (`main`): коммит исходников 0.11.1-beta, коммит документации и инструментов, тег `v0.11.1-beta`.
- Выполнен бэкап 0.11.1-beta: `BF-Launcher-src-20261223-0.11.1-beta`, `BF-Portable-Launcher-2026-20261223-0.11.1-beta`, `BF-Portable-Launcher-2025-20261223-0.11.1-beta`.
- Договорённость: документация, журнал, коммиты и бэкапы ведутся при каждой значимой работе (порядок — в `README.md`).

## 2026-12-23 · 0.12.0-beta — откат и сброс настроек ботов
- `BotSettingsService`: добавлены `OverrideStale` (для BF3 — сравнение sha256 глобального `BotMod\enhanced.ini` с отпечатком в `enhanced_<порт>.ini`; для старых файлов без отпечатка — сравнение времени изменения), `BackupFilePath`, `HasBackup`, `LoadBackupValues` (значения из `.launcher-bak`).
- `ServerSettingsWindow`: блок «Изменённые параметры» — список отличий от значений по умолчанию, кнопка «Вернуть по умолчанию» у каждого и «Сбросить все изменённые (N)»; кнопка «Вернуть предыдущие настройки (.launcher-bak)» (подставляет значения в форму); жёлтое предупреждение об устаревшем BF3-переопределении.
- Локализация: +12 ключей `botset.*` во всех 7 языках (паритет 800 ключей).
- Тесты: `botstest` 104/104 (+9 проверок: `.launcher-bak` и устаревание переопределения BF3/BC2), `transfertest` 45/45.
- Живая проверка UI: окно «Настроить» для BF3 (AltBotMod 35.2) — блок изменённых параметров отображается; переключение «Разное оружие у ботов» добавило строку «выкл (по умолчанию вкл)» и кнопки сброса; «Вернуть по умолчанию» вернуло значение и строку; «Отмена» — файлы не изменились (`enhanced.ini`, `Startup.txt` без изменений).
- `VERSION` → `0.12.0-beta`; опубликованы GUI 2026/2025 и CLI в оба портативника; README портативников дополнены «Что нового в 0.12.0».
- Бэкапы 0.12.0-beta: `BF-Launcher-src-20261223-0.12.0-beta`, `BF-Portable-Launcher-2026-20261223-0.12.0-beta`, `BF-Portable-Launcher-2025-20261223-0.12.0-beta` (после публикации); git-коммит и тег `v0.12.0-beta`.

## 2026-12-23 · Живая проверка RCON/раундов на BF4 и релиз 0.12.1-beta
- Стенд: `bf4-bots` (34 бота), MapList на время проверки: `MP_Siege ConquestLarge0 2` → `MP_Flooded RushLarge0 1`; после проверки `MapList.txt` восстановлен (29 байт), `BanList.txt` 0 байт, сервер остановлен, лаунчер закрыт.
- Подтверждено вживую:
  - «Перезапустить раунд» (`mapList.restartRound`) — «Раунд перезапущен.», таймер раунда сбросился 4:09 → 0:16, счёт обнулился.
  - «Следующая карта» (`mapList.runNextRound`) — «Переход к следующей карте.»; на карте с двумя раундами переключается на следующий раунд той же карты (Siege → Siege), на карте с одним раундом — на следующую карту (Flood Zone → Siege of Shanghai).
  - Автообновление статуса (7 с) и уведомление о смене карты: в консоли RCON/журнале «Запущена карта: Flood Zone (Rush)».
  - «Завершить раунд» в 0.12.0 отправляла `mapList.endRound` без аргумента → сервер BF4 отвечал `InvalidArguments` (баг). Синтаксис: `mapList.endRound <teamId>` (номер победившей команды; подтверждено B3 PowerAdmin/AdKats и живым сервером: с `1`/`2` ответ `OK` или `UnableToEndRound` в зависимости от фазы раунда; в фазе PRE_GAME/начала раунда — `UnableToEndRound`).
- Исправлено: `RconControlService.EndRoundAsync` шлёт `mapList.endRound 1`; в `botstest` добавлена проверка «rcon end round sends winner team»; `botstest` 105/105, `transfertest` 45/45.
- Живая проверка после публикации 0.12.1: кнопка «Завершить раунд» больше не даёт `InvalidArguments`, показывает ответ сервера `UnableToEndRound` (на тестовом BotMod-сервере в фазе начала раунда сервер его отклоняет; команда отправляется корректно).
- Выпуск: `VERSION` → `0.12.1-beta`, опубликованы GUI 2026/2025 и CLI, README портативников и `CHANGELOG.md` обновлены, бэкапы `BF-Launcher-src-20261223-0.12.1-beta` и `BF-Portable-Launcher-2026/2025-20261223-0.12.1-beta`, коммит и тег `v0.12.1-beta`.

## 2026-12-23 · 0.13.0-beta — уведомления и журнал
- `LogLevels` (`Launcher.Core/LogLevels.cs`): уровень строки журнала лаунчера по ключевым словам (ошибка / предупреждение / информация), серверных логов — по маркерам `: Info:/Warning:/Error:`, токену `(Error)` и запасному шаблону `[12:00:00] Error: …`; строки без маркера наследуют уровень предыдущей. Фильтр «Все / INFO / WARN / ERROR».
- «Журнал»: комбо «Уровень:» (`LogLevelCombo`), кнопка «Экспорт…» (`LogExportButton`) — сохраняет видимый отфильтрованный текст в `.txt` (UTF-8 без BOM), пишет в журнал «Журнал сохранён: путь»; пустой журнал не экспортируется. Панель журнала переведена на `WrapPanel`, при узком окне кнопки переносятся на вторую строку.
- Тосты `NotifyOperationResult` для «Запустить/Остановить стенд», «Запустить/Остановить серверы», «Всё + портал», «Стоп всё» и трея, карточек серверов и бот-серверов, «Запустить/Остановить всё с ботами»; при ошибке — тост «Операция не выполнена» с текстом ответа.
- Локализация: +19 ключей (`log.level_label`, `log.level_all`, `log.filter_none`, `log.export_button`, `log.export_title`, `log.export_done`, `log.export_failed`, `log.export_empty`, `notify.op_failed_title`, `notify.op_stand_started/stopped`, `notify.op_servers_started/stopped`, `notify.op_all_started/stopped`, `notify.op_server_started/stopped`, `notify.op_bots_started/stopped`) во всех 7 языках; паритет 819 ключей.
- Тесты: `botstest` 113/113 (+8 проверок `LogLevels`), `transfertest` 45/45.
- Живая проверка UI (0.13.0-beta, профиль 2026): заголовок «Бета 0.13.0»; вкладка «Журнал» — «Уровень: ERROR» → «Строк выбранного уровня не найдено.», поиск «Остановка» оставляет одну строку, «Экспорт…» → диалог «Экспорт журнала» → файл UTF-8 без BOM (60 байт) с отфильтрованной строкой, в журнале лаунчера «Журнал сохранён: …»; тост «Серверы остановлены / Игровые серверы остановлены».
- Уборка: тестовый файл экспорта удалён, поиск очищен, лаунчер закрыт, `MapList.txt` 29 байт, `BanList.txt` 0 байт, серверы не запускались.
- Выпуск: `VERSION` → `0.13.0-beta`, опубликованы GUI 2026/2025 и CLI, README портативников и `CHANGELOG.md` обновлены, бэкапы `BF-Launcher-src-20261223-0.13.0-beta` и `BF-Portable-Launcher-2026/2025-20261223-0.13.0-beta`, коммит и тег `v0.13.0-beta`.

## 2026-12-23 · Живые проверки RCON и релиз 0.13.1-beta
- Стенд/сервер: `bf4-bots` (мод Battl4Bots beta SanDiegoLAN, 34 бота), тест на профиле 2026 (сначала 0.13.0-beta, затем 0.13.1-beta).
- «Завершить раунд»: в фазе игры (`ROUND OVER! Winning team is 1, round time is 147 seconds`; повторно с `2` — `winning team is 2, round time is 91 seconds`) раунд реально завершается, но сервер BF4 отвечает `UnableToEndRound`; раньше UI показывал «Ошибка RCON: UnableToEndRound». Причина «странных» перезапусков раунда — `vars.roundRestartPlayerCount 1` в Startup.txt: при 0 живых игроков сервер сам вызывает `runNextRound` каждые ~60–95 с; для чистой проверки временно (через RCON, без записи в файлы) ставились `vars.roundRestartPlayerCount 0` и `vars.roundStartPlayerCount 0`.
- Drag&drop MapList: «Добавить» Dawnbreaker/Air Superiority → перетаскивание второй строки выше первой — порядок в списке сменился («1. Dawnbreaker…», «2. Siege of Shanghai…»), выбранная строка наверху; файл MapList.txt на диске не изменился (29 байт), после «Загрузить» редактор вернулся к `1. Siege of Shanghai — Conquest Large ×2 • сейчас`.
- Смена пароля RCON: на запущенном сервере введён `QaPass130` → «Пароль RCON изменён на сервере и сохранён в Startup.txt и батнике.»; Startup.txt `admin.password "QaPass130"`, `!StartServer.bat` `ADMINPASSWORD=QaPass130` (остальные батники не тронуты, старые `.launcher-bak` не перезаписаны); вход по старому паролю → `InvalidPasswordHash`, по новому → `OK` (без перезапуска сервера). Возврат `CIARPlOg` через UI: хэши Startup.txt и батников совпали с исходными, вход по старому паролю снова OK, по новому — `InvalidPasswordHash`. Тестовые снимки истории `20261223-115153-002__bf4-1` и `20261223-115313-807__bf4-1` удалены.
- Кик/«Убить» для бота `[BOT] Pilot US` → `! Ошибка RCON: InvalidPlayerName` (ожидаемо; живого игрока проверить не удалось — клиента BF4 на ПК нет, есть только BC2-клиент, а BC2 не поддерживает Frostbite RCON).
- Пункт «Напоминалка о клиентских файлах»: в UI уже есть — блок «Настройки → Клиентские файлы» (`clients.desc` про BFUlauncher.exe для BF3/BF4/BF Hardline и `host=` в bfbc2.ini) и диалог после успешного копирования (`ShowClientReminderAsync`, `clients.remind_*`); все 7 языков на месте; правок не потребовалось.
- Исправлено в 0.13.1-beta: `RconControlService.EndRoundAsync` при ответе `UnableToEndRound` сверяет тикеты команд до/после (`TeamTickets`) — при 0 после завершения раунда возвращает «Раунд завершён.»; если тикеты уже 0 (прогрев) — сообщение `rcon.round_end_warmup`; подсказка `rcon.quick_hint` исправлена (смена пароля на запущенном сервере применяется сразу); `HandleRconMapChange` игнорирует пустые карту/режим (нет тоста «Запущена карта: ()»). Локализация: +1 ключ (паритет 820).
- Тесты: `botstest` 115/115 (+2: подтверждение завершения по тикетам; сообщение прогрева), `transfertest` 45/45.
- Живая проверка 0.13.1-beta: «Завершить раунд» при тикетах 800/800 → консоль «Раунд завершён.» и лог `ROUND OVER! Winning team is 1, round time is 94 seconds`; затем при 0:41 → снова «Раунд завершён.» (`round time is 41 seconds`); после перехода раунда через ~61 с в консоли и журнале нет ложной строки «Запущена карта: ()».
- Уборка: `bf4-bots` остановлен штатно, лаунчер закрыт, файлы сервера совпадают с исходными (Startup.txt 1346 б, батники 569/570/570/570, MapList.txt 29 б, BanList.txt 0 б), снимки истории — исходные 6, временные файлы удалены.
- Выпуск: `VERSION` → `0.13.1-beta`, опубликованы GUI 2026/2025 и CLI (GUI перепубликован после исправления пустой карты), README портативников, `CHANGELOG.md`, `README.md` обновлены, бэкапы `BF-Launcher-src-20261223-0.13.1-beta` и `BF-Portable-Launcher-2026/2025-20261223-0.13.1-beta`, коммит и тег `v0.13.1-beta`.

## 2026-12-23 · План работ (отложено)
- Создан `docs/PLAN.md` — отложенный план: живая проверка кика/убийства живого игрока; тосты поверх игры (после теста на клиенте); проверка обновлений лаунчера; пресеты запуска/массовые операции/полировка UI; подсказка в UI про BotMod-ботов; отдельный запуск «с пометкой боты» (отложен по решению пользователя). Ссылка добавлена в `README.md`.

## 2026-12-23 · Hardline: исправлен респавн после смерти (таблицы `bfh_*` и Blaze от 07.10.2026)
- Причина: в базе `bf` отсутствовали 8 таблиц `bfh_*`; Blaze писал `Table 'bf.bfh_usersettings' doesn't exist` и `Table 'bf.bfh_talliedconsumables' doesn't exist`, `InventoryComponent::getItems` отвечал `ERR_DB_TRANSACTION_NOT_COMPLETE` (186 ERR / 0 OK), после чего игрок кикался с `SecureReason_ServerMaintenance`.
- Бэкап перед изменениями: `C:\BF-portableProekt\backups\bfh-fix-20261223\` (`bf-db-before-bfh-tables.sql`, `BlazeServerU.exe.20260825`, `BlazeServerU.pdb.20260825`, `config.ini`, `bf.sql.source`).
- В базу `bf` импортированы 8 таблиц из `C:\BF-Portable\bf.sql`: `bfh_battlepacks`, `bfh_boosts`, `bfh_playerstats`, `bfh_playerstats2`, `bfh_playerstatsunlock`, `bfh_talliedconsumables`, `bfh_unlocks`, `bfh_usersettings` (2156 строк; `bfh_boosts`, `bfh_playerstats2`, `bfh_usersettings` пустые).
- `C:\BF-Portable2026\blazeserver\BlazeServerU.exe` заменён на версию от 07.10.2026 (SHA256-префикс `1BCAD92F5F9AC32B`), `BlazeServerU.pdb` — на `ADDCC50D375CE3FC` из `C:\BF-Portable\Blazeserver`; стенд и `bfh-bots` запущены через CLI лаунчера.
- Проверка после запуска (`bfh_server_Final` PID 16760): `onGetItems: result=0` — 30 из 30, `ERR_DB_TRANSACTION_NOT_COMPLETE` = 0, `SecureReason_ServerMaintenance` = 0; в логе Blaze ошибок БД нет; `bfh_talliedconsumables` пополнилась до 29 строк. `VERSION` не менялась (изменений кода лаунчера нет).
- Осталось: пользователю переподключиться в Hardline и подтвердить респавн после смерти.

## 2026-12-23 · Hardline/Battlelog: откат `BlazeServerU.exe` из-за `ShMem: ERROR`
- После обновления Blaze 2.0.470-Beta окно показывало `ShMem: ERROR`, а Battlelog не видел сервер. Причина: новый exe создаёт общую память `Global\BlazeServerStats`; без прав администратора (`SeCreateGlobalPrivilege`) создание `Global\` недоступно. Battlelog (`getServerBrowserh.php`, `getServerBrowser.php`, `getServerBrowser4.php`, `getServerBrowsermohw.php` и др.) читает `Local\BlazeServerStats`.
- Файлы нового exe/PDB сохранены в `C:\BF-portableProekt\backups\bfh-fix-20261223\` (`BlazeServerU.exe.20261007`, `BlazeServerU.pdb.20260912`). В `C:\BF-Portable2026\blazeserver` возвращены прежние `BlazeServerU.exe` (25.08.2026, SHA256-префикс `D0F7CD538761BE4A`, 2.0.183-Beta) и `BlazeServerU.pdb` (`BA7498CC3723F07D`). Таблицы `bfh_*` в базе `bf` оставлены.
- Проверка: в окне Blaze `ShMem: READY`, `Database: ONLINE`, `Active Servers: 1`; PHP FFI читает `isWriting=0 totalGames=1`, GID 2, `ctype=havana_server`, `name=BF Hardline Server 1`, `level=mp_hills`, `mode=Hostage0`; `GET /getServerBrowserh.php` (Host battlelog.battlefield.com) — 200, в ответе строка `BF Hardline Server 1`, запросы пользователя в Apache обслуживаются.
- Hardline: `onGetItems: result=0` — 30 из 30, `ERR_DB_TRANSACTION_NOT_COMPLETE` = 0, `SecureReason_ServerMaintenance` = 0. Сервер один раз перезапустился в 13:04:50 (лог перезаписан, причина не зафиксирована); текущий PID 16596 стабильно работает, лаунчер открыт.

## 2026-12-23 · Hardline: после смерти не было кнопки деплоя — смена режима `Hostage0` на `TurfWarLarge0`
- Причина: MapList был в режиме `Hostage0` (Rescue) — раундовый режим с одной жизнью; после смерти игрок остаётся наблюдателем до конца раунда (раунды по 180 с), тогда как боты Thugbot возрождаются в том же раунде. В логе: `RESCUE Round #1 Over! Winning team is 2, round time is 180 seconds`, `RESCUE Round #2 Over! ... 180 seconds`; `BFServerSoldierHealthStateDead::enter Player Alex ... killed by ...` и возврат в игру на следующем раунде.
- Бэкап: `C:\BF-Portable2026\Battlefield_BFH_Server\Instance\Admin\MapList.txt.launcher-bak`. В `MapList.txt` все 5 карт переведены на `TurfWarLarge0` (Conquest Large): `MP_Hills`, `XP1_Sawmill`, `xp25_bank`, `xp25_sawmill`, `xp3_cistern02`.
- Применено на работающем сервере: `mapList.load` → `mapList.list` (5 записей `TurfWarLarge0`) → `mapList.runNextRound`; `serverInfo`: `TurfWarLarge0 xp1_sawmill`, 31/64, счёт 1000:1000; `Alex` в списке игроков. `getItems`/кики — без ошибок.
- Осталось: пользователю проверить респавн после смерти в новом режиме.

## 2026-12-23 · 0.14.0-beta — тосты не забирают фокус и пропускают клики
- `Launcher.Core/ToastWindowEffects.cs`: Win32-стили `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT`, `SetWindowSubclass` для `WM_NCHITTEST → HTTRANSPARENT`; `Launcher.Gui/ToastWindow.cs`: `ShowActivated = false`, применение стилей и subclass при `Opened`, снятие subclass при `Closed`, убран `PointerPressed` (клик больше не закрывает тост). Вариант с `WS_EX_LAYERED` проверен и отклонён — ломает отрисовку окна Avalonia.
- Живая проверка на реальном `ToastWindow` (временный harness): `focus_unchanged=True`, `exstyle=0x82000A8`, `hit_is_toast=False` (точка в центре тоста попадает в окно под ним), скриншот подтверждает отрисовку тоста.
- Тесты: `botstest` 121/121 (+6 проверок `ToastWindowEffects`), `transfertest` 45/45.
- Выпуск: `VERSION` → `0.14.0-beta`, опубликованы GUI 2026/2025 и CLI, обновлены `CHANGELOG.md`, `README.md`, `README.txt` в обоих портативниках, `docs/PLAN.md` (пункт про тосты убран); бэкапы `BF-Launcher-src-20261223-0.14.0-beta` и `BF-Portable-Launcher-2026/2025-20261223-0.14.0-beta`, коммит и тег `v0.14.0-beta`.

## 2026-12-23 · Живая проверка кика и убийства живого игрока (BF4, 0.14.0-beta)
- Запущен `BF4 Server 1` (`bf4-1`, порт 25100, RCON 47800, Conquest Large `MP_Siege`); игрок `Alex` зашёл (`listPlayers all`: 1 игрок, team 2).
- `bf-launcher-cli.exe rcon bf4-1 admin.killPlayer Alex` → `OK: OK` (команда принята сервером; `RconControlService.KillAsync` в UI отправляет ту же команду).
- `bf-launcher-cli.exe rcon bf4-1 admin.kickPlayer Alex` → `OK: OK`; через 3 с `serverInfo` 0/64, `listPlayers` пуст, в логе `UserRemoved` / `NotifyPlayerRemoved` и `SecureReason_KickedByAdmin` для BlazeId 1. `RconControlService.KickAsync` отправляет `admin.kickPlayer <player> <reason>`.
- `bf4-1` после проверки остановлен; лаунчер был закрыт перед остановкой через CLI, чтобы авто-перезапуск не поднял сервер снова. `bfh-bots` и стенд работают, лаунчер 0.14.0-beta открыт. `docs/PLAN.md`: пункт «Кик и убийство живого игрока» убран.

## 2026-12-23 · 0.15.0-beta — жёлтый статус конфликта портов и переключение серверов
- `ServiceState.Conflict` + поля `ServiceStatus.ConflictServiceId/ConflictServiceLabel/ConflictPort`: конфликт обычного сервера и сервера с ботами одной игры на общих портах теперь оформляется отдельным жёлтым статусом «конфликт порта» (`#f2c14e`) с указанием занявшего порт сервера и PID; чужие процессы на порту остаются красной ошибкой. `FindBotMarkerOwner` проверяет владельца процесса, `FindNormalOwnerForBot` работает и для BFH (без переключаемого лоадера).
- `ServiceManager.StartReplacingAsync`: по подтверждению штатно останавливает конфликтующий сервис, ждёт 500 мс и запускает выбранный; `StartInternalAsync` при прямом запуске конфликта возвращает понятную ошибку; `StopSelectableServersAsync` пропускает `Conflict`, чтобы не принять чужой процесс за свой. `ServiceManager.IsSameGameConflict` используется GUI.
- GUI: `StateText/StateColor` знают `Conflict`; при нажатии «Запустить» на жёлтой карточке (обычной или бот-сервера) показывается диалог `ConfirmAsync` «Порт 25100 уже занят» с кнопкой «Остановить и запустить»; после подтверждения отмечается ручная остановка конфликтующего сервиса (защита от автоперезапуска) и вызывается `StartReplacingAsync`.
- Локализация: +6 ключей (`state.conflict`, `conflict.dialog_title`, `conflict.dialog_text`, `conflict.confirm_button`, `status.port_conflict_same_game`, `log.conflict_switch`) во всех 7 языках; добавлен `Localization.HasTranslation` для проверки паритета.
- Тесты: `botstest` 134/134 (+13 проверок статуса конфликта, паритета локализации и форматирования), `transfertest` 45/45.
- Живая проверка (новый GUI и CLI из Release): `BF4 Server 1` запущен (PID 11244, порт 25100) → карточка `BF4 (боты)` показывает жёлтый статус «конфликт порта» и «порт 25100 занят сервером «Battlefield 4 Server 1» (PID 11244)…»; по «Запустить» открывается диалог «Порт 25100 уже занят» с кнопкой «Остановить и запустить»; после подтверждения остановлен обычный сервер, запущен `bf4-bots` (PID 13796), `bf4-1` перешёл в жёлтый конфликт. Обратное переключение с карточки `BF4 Server 1`: подтверждение → остановлен `bf4-bots`, запущен `bf4-1` (PID 16048), `bf4-bots` в жёлтом конфликте. Также проверено отображение жёлтого конфликта `BFH Server 1` при работающем `BFH (боты)` (PID 16596). После проверки `BF4 Server 1` и `bf4-bots` остановлены, `bfh-bots` и стенд работают.
- Выпуск: `VERSION` → `0.15.0-beta`; опубликованы GUI 2026/2025 и CLI 2026/2025 (заголовки «Бета 0.15.0», CLI 0.15.0-beta); обновлены `CHANGELOG.md`, `README.md`, `README.txt` в обоих портативниках, `docs/PLAN.md` (пункт про конфликт BF4 убран), `docs/launch-guide*` и HTML-руководства; бэкапы `BF-Launcher-src-20261223-0.15.0-beta`, `BF-Portable-Launcher-2026-20261223-0.15.0-beta`, `BF-Portable-Launcher-2025-20261223-0.15.0-beta`; git-коммит и тег `v0.15.0-beta`.

## 2026-12-23 · Battlelog: остановленный BF4 больше не отображается как активный
- Причина: `BlazeServerU` после остановки сервера не удаляет его запись из `Local\BlazeServerStats` (в памяти оставалась запись GID 12 «Battlefield 4 Server 1» с `ctype=warsaw_server` при отсутствии процесса `bf4_Server_Final.exe`); `getServerBrowser4.php` выводил все слоты с `ctype=warsaw_server` без проверки.
- Решение (изменены только файлы портала 2026; код лаунчера и `VERSION` не менялись): добавлен `C:\BF-Portable2026\Xampp\htdocs\includes\active_servers.php` — через PowerShell `Get-CimInstance Win32_Process -Filter` по `bf4_Server_Final.exe`, `bfh_server_Final.exe`, `bf3_server_Final.exe`, `mohw_server_Final.exe` читает `CommandLine` и извлекает `-Server.ServerName`; `blaze_server_is_active($gnam)` сравнивает нормализованное имя. При неудаче опроса функция возвращает `true` (ничего не скрывается).
- Фильтр подключён в `getServerBrowser4.php`, `getServerBrowserh.php`, `getServerBrowser.php`, `getServerBrowsermohw.php` и в выпадающие списки ServerInfo: `bf4/pages/serverbrowser4.php`, `bfh/pages/serverbrowserh.php`, `pages/serverbrowser.php`. Синтаксис PHP (`php -l`) всех файлов проверен.
- Проверка через HTTP: при работающем `bfh-bots` (PID 13072) и остановленных BF4 `getServerBrowser4.php` не содержит «Battlefield 4 Server 1» (`skip=True`), `getServerBrowserh.php` содержит «BF Hardline Server 1»; при запущенном `bf4-1` (PID 10684) `getServerBrowser4.php` снова содержит сервер и ссылку `startBF4`; после остановки BF4 через GUI снова скрыт, BFH остаётся. `getServerBrowser.php` и `getServerBrowsermohw.php` отвечают HTTP 200. Запрос занимает ~0.45–0.75 с (опрос процессов через PowerShell).
- Бэкап оригиналов: `C:\BF-portableProekt\backups\bf4-browser-fix-20261223\` (7 изменённых файлов). Портативник 2025 не менялся — там браузер использует БД и проверку `checkDuringTime`.
- Состояние после проверки: `bf4-1` и `bf4-bots` остановлены, `bfh-bots` работает (PID 13072), лаунчер 0.15.0-beta открыт.

## 2026-12-24 · Battlelog: BF3-сервер не отображался из-за имени в Startup.txt
- Причина: в `Battlefield_3_Server\Instance\Admin\Startup.txt` задано `vars.serverName "Battlefield 3 Server 1"`, и при загрузке сервер применяет его поверх `-Server.ServerName "Battlefield 3 Server"` из командной строки. В `Local\BlazeServerStats` BF3-слот имел `gnam="Battlefield 3 Server 1"` (`ctype=bf3_server`), а фильтр `active_servers.php` сравнивал его только с именем из командной строки и скрывал сервер. В старой копии тестера (`E:\Тестовая версия\BF-Portable2026`) не было `active_servers.php` и обновлённых 23.12 файлов портала.
- Решение (файлы портала 2026; код лаунчера и `VERSION` не менялись):
  - `active_servers.php`: добавлено чтение `vars.serverName` из `Instance\Admin\Startup.txt` по пути из `-serverInstancePath` каждого запущенного серверного процесса; имена из Startup.txt добавляются к именам из командной строки (`blaze_startup_server_name`).
  - `pages/serverbrowser.php`: фильтр ctype исправлен на строгую проверку `bf3_server`/`bf3_client`, чтобы BF4-слоты не попадали в выпадающий список ServerInfo на странице BF3.
- Проверка: `php -l` обоих файлов — без ошибок; `blaze_active_server_names()` возвращает `["battlefield 4 server 1","battlefield 3 server","battlefield 3 server 1"]`; `http://localhost/getServerBrowser.php` (HTTP 200) отдаёт блок `Battlefield 3 Server 1` и не содержит BF4.
- Копия тестера `E:\Тестовая версия\BF-Portable2026` обновлена: 8 файлов портала скопированы из `C:\BF-Portable2026\Xampp\htdocs` (включая `includes\active_servers.php`), `config.cfg` и `Startup.txt` не тронуты; бэкап прежних файлов — `C:\BF-portableProekt\backups\bf3-browser-fix-20261224\tester-portal-before\`. Патч для тестера: `E:\Тестовая версия\bf3-browser-fix-20261224.zip`. Архив `E:\Тестовая версия\BF-Portable2026.rar` от 22.12 не менялся (в нём старый портал).
- Бэкап моих оригиналов: `C:\BF-portableProekt\backups\bf3-browser-fix-20261224\` (`active_servers.php`, `serverbrowser.php`).

## 2026-12-24 · Бот-моды BF4/BF3: «30 на 30» → «32 на 32» (убраны резервные слоты людей)
- Причина: в обоих модах по 2 слота на команду всегда резервировались под людей (`HUMAN_SLOTS_PER_TEAM = 2` в BF4 `core.c` и BF3 `core.c`; в BF3 `roster_targets()` отдельно передавала резерв 1/2). На 64-слотовом сервере максимум ботов был 30+30=60, поэтому при 63 ботах получалось «30 на 30».
- Решение (код лаунчера и `VERSION` не менялись):
  - BF4 (`BF4-BotMod-betaSanDiegoLAN` и `Bots for the BF4 server (13.12.26)`): `HUMAN_SLOTS_PER_TEAM = 0`, из ответа `!bots` убран текст про «0 free slots»; пересобрано 64-битным MinGW (`build.bat`).
  - BF3 (`Battlefield-3-BotsAltBotMod`): `HUMAN_SLOTS_PER_TEAM = 0`, добавлена `human_slots_per_team()` (0 для обычных режимов, 1 для Squad DM / Squad Rush), используется в `team_capacity()`, `roster_targets()` и `!bots`; пересобрано 32-битным i686 MinGW-w64 16.2.0 (скачан во временную папку, т.к. `C:\mingw32` в системе отсутствовал).
  - Обновлены исходники и DLL: установленные `Battlefield_4_Server\BotModCore.dll`, `Battlefield_3_Server\BotModCore.dll`, `BotMod\src\core.c`, пакеты в `Bots\...`, зеркало `C:\BF-portableProekt\Battlefield-3-Bots---AltBotMod-main`.
- Проверка: `botstest` 134/134, `transfertest` 45/45. С временным `BotMod\botcount.txt = 63` запускались `bf4-bots` и `bf3-bots` через CLI:
  - BF4 (beta SanDiegoLAN): `serverInfo` 62/64, `listPlayers` — US 31 / RU 31 (было 30/30); расчёт ростера при одном человеке даёт 31/32 бота + человек = 32×32.
  - BF4 (13.12.26): сборка проверена так же — 62/64, US 31 / RU 31.
  - BF3: `serverInfo` 63/64, `listPlayers` — team1 32 / team2 31 (было максимум 60); при входе человека в команду с 31 ботом — 32×32. Юнит-проверка `bm_roster_targets(2,32,0,63,...)`: 0 людей → 32/31 бот, 1 человек → 31/32 бота (32×32); запас 1 для SQDM сохранён.
  - После проверки серверы остановлены, `botcount.txt` возвращён в 35.
- Копия тестера `E:\Тестовая версия\BF-Portable2026`: обновлены установленные DLL BF3/BF4, DLL и исходники пакетов (`BF4-BotMod-betaSanDiegoLAN`, `Battlefield-3-BotsAltBotMod`, `Bots for the BF4 server (13.12.26)`), `BotMod\src\core.c`; `botcount.txt` тестера не менялся (35). Бэкап — `C:\BF-portableProekt\backups\botmods-32v32-20261224\tester-before\`, патч — `E:\Тестовая версия\botmods-32v32-fix-20261224.zip`.
- Бэкап моих оригиналов: `C:\BF-portableProekt\backups\botmods-32v32-20261224\` (16 файлов + `runtime-before\BotMod-botcount.txt`).
- Осталось: тестеру выставить 63 бота и зайти в игру (64-й слот занимает игрок → 32×32); при 64 ботах сервер полностью заполнится ботами и человек не сможет зайти.

## 2026-12-28 · 0.16.0-beta — пресеты запуска и полировка UI (пункт 2 плана)
- Решение пользователя: массовые операции не делать (для домашнего ПК не нужны); сделать пресеты запуска и полировку UI; кнопки на странице «Серверы с ботами» пока не трогать.
- Пресеты запуска (`LaunchPresetService.cs`, `LaunchPreset`, `settings.json`: `LaunchPresets`, `SelectedPresetId`):
  - строка «Пресет:» в главном окне: выбор, `Запустить пресет` (стенд + серверы + Battlelog, если включено), `Остановить` (только игровые серверы пресета, стенд не трогает), `Настроить…` (`LaunchPresetWindow.cs`: name, серверы — стенд поднимается автоматически, обычный и бот-сервер одной игры вместе нельзя, открытие Battlelog, создать/удалить);
  - стартовые пресеты при первом запуске: «BF4 — боты», «BF3 — боты», «Только Battlelog», «BF4 — без ботов» (только доступные в профиле); автозапуск при открытии лаунчера запускает выбранный пресет; экспорт/импорт настроек переносит пресеты (FormatVersion 1, поля добавлены);
  - CLI: `presets`, `preset-start <id|название>`, `preset-stop <id|название>`; `ServiceManager.StartPresetAsync/StopPresetAsync`.
  - локализация: новые ключи в `Localization.Extra.cs` для всех 7 языков (а также исправлены подсказка «Настроить» и подпись автозапуска в базовых файлах).
- Полировка UI: подписи разделов в левой панели (ширина 64→56), активный язык заметнее, верхние кнопки на `WrapPanel` (переносятся при узком окне), обновлена подсказка `svc.settings_tip`; страница «Серверы с ботами» оставлена как есть.
- Проверка: `botstest` 153/153 (+19 проверок пресетов и локализации), `transfertest` 50/50 (+5 проверок экспорта/нормализации). Живой запуск опубликованного 0.16.0: `Запустить пресет` с «BF4 — боты» → запущен `bf4-bots` (PID 6436, `serverInfo` OK), пресет открыл Battlelog в Edge; `Остановить` → `bf4-bots` остановлен, стенд остался; редактор показывает 4 стартовых пресета, бот-серверы сверху. CLI с временными настройками: `presets` печатает 4 пресета, `preset-start "Только Battlelog"` → OK.
- Публикация: `VERSION` → `0.16.0-beta`; опубликованы GUI 2026/2025 и CLI 2026/2025, руководства скопированы в портативники, `README.txt` обновлены; `CHANGELOG.md`, `README.md`, `docs/PLAN.md` обновлены.
- Бэкапы до изменений: `BF-Launcher-src-20261228-0.15.0-beta`, `BF-Portable-Launcher-2026-20261228-0.15.0-beta`, `BF-Portable-Launcher-2025-20261228-0.15.0-beta`.
- Работающие после проверки: стенд (mysql 5516, apache 8200, blaze 3664, bc2-emu 2444) и лаунчер 0.16.0 (PID 100); игровые бот-серверы остановлены, `BotMod\botcount.txt` = 35. Мои настройки `%LOCALAPPDATA%\BF-Launcher-2026\settings.json` теперь содержат стартовые пресеты.

## 2026-12-28 · 0.16.1-beta — отдельные кнопки «Папка мода» и «Папка настроек»
- Запрос пользователя: во вкладке «Серверы с ботами» кнопка «Папка мода» у трёх модов (AltBotMod BF3 и оба варианта Battl4Bots BF4) открывала одну папку `BotMod`; сделать оба варианта — переименовать кнопку настроек и добавить отдельную кнопку папки пакета мода; уточнить порядок обновления мода.
- Решение:
  - `BotModCatalog.ModFilesDir(mod)` возвращает папку пакета мода (`mod.Folder`, `Bots\<мод>`); `ConfigDir` без изменений (BC2 — своя папка мода, BFH — папка сервера, BF3/BF4 — общий `BotMod`).
  - В карточке бота две кнопки: «Папка мода» (`bots.mod_files_button`) открывает пакет в `Bots\<мод>`, «Папка настроек» (`bots.mod_folder_button`) — папку настроек; подсказки во всех 7 языках поясняют общий `BotMod` у BF3/BF4. Обработчики `OnOpenBotModFilesFolderClick` / `OnOpenBotModSettingsFolderClick`, общий `OpenFolder`.
  - В руководствах (RU/EN 2025/2026) и `README.txt` добавлено, как обновить мод: свежую папку с `mod.json` в `Bots\` или «Установить мод…», затем «Проверить обновления» → «Обновить» / выбор в списке; настройки `BotMod` не перезаписываются.
- Проверка:
  - `dotnet build BF-Launcher.sln -c Release` — успешно (3 старых предупреждения CS8601);
  - `botstest` 167/167 (+7 проверок путей папок и +7 локализаций), `transfertest` 50/50;
  - опубликовано в оба портативника; живой запуск 2026: заголовок «Бета 0.16.1», на вкладке у всех 4 карточек видны обе кнопки; «Папка мода» для BF4 открыла `C:\BF-Portable2026\Bots\BF4-BotMod-betaSanDiegoLAN`, «Папка настроек» — `C:\BF-Portable2026\BotMod` (проверено по адресной строке Проводника); 2025 — заголовок «Бета 0.16.1»; CLI — `0.16.1-beta`. Лаунчеры и проверочные окна Проводника закрыты, стенд работает, `botcount.txt` не менялся.
- Публикация/бэкапы: `VERSION` → `0.16.1-beta`; опубликованы GUI/CLI 2026/2025, руководства и `README.txt` обновлены в обоих портативниках. Бэкап до изменений — `BF-Launcher-src-20261228-0.16.0-beta`, `BF-Portable-Launcher-2026-20261228-0.16.0-beta`, `BF-Portable-Launcher-2025-20261228-0.16.0-beta` (сделан ранее); после публикации — `BF-Launcher-src-20261228-0.16.1-beta`, `BF-Portable-Launcher-2026-20261228-0.16.1-beta`, `BF-Portable-Launcher-2025-20261228-0.16.1-beta`.

## 2026-12-28 · 0.17.0-beta — поддерживаемые версии клиентов
- Запрос пользователя: указать информацию о поддерживаемых версиях клиентов, так как после обновления EA от 10 декабря 2026 года новые версии клиентов BF3/BF4/BF Hardline не подходят.
- Источник: 10.12.2026 EA/DICE выпустили обновление ПК-клиентов Battlefield 3, Battlefield 4 и Battlefield Hardline (публикации ixbt.games, playground.ru, wol.su); BC2 и MOHW в обновлении не участвовали.
- Решение:
  - в `MainWindow.axaml` в блок «Клиентские файлы» добавлен янтарный блок «Поддерживаемые версии клиентов» (`ClientsVersionsTitle`, `ClientsVersionsNote`);
  - новые ключи `clients.versions_title`, `clients.versions_note`, `clients.versions_remind` во всех 7 языках; короткое предупреждение `clients.versions_remind` добавлено в диалог подтверждения копирования и напоминание после копирования (`ShowClientReminderAsync`);
  - в руководствах RU/EN (2025/2026) добавлен callout «Важно/Note» в раздел 7; HTML-руководства пересобраны (`regen-html-guide.py` и `regen-html-guide-2025.py`);
  - в `README.txt` обоих портативников добавлено предупреждение в блок «Клиентские файлы» и раздел «Что нового в 0.17.0»; в `README.md` — ограничение в «Известные ограничения».
- Проверка:
  - `dotnet build BF-Launcher.sln -c Release` — успешно (3 старых предупреждения CS8601);
  - `botstest` 175/175 (+7 проверок локализации ключей версий и +1 проверка текста про 10.12.2026), `transfertest` 50/50;
  - живой запуск 2026 после публикации: заголовок «Бета 0.17.0»; в «Настройки» → «Клиентские файлы» виден блок «Поддерживаемые версии клиентов» с текстом про 10.12.2026, BC2/MOHW (скриншот проверен); 2025 — заголовок «Бета 0.17.0»; CLI — `0.17.0-beta`. Лаунчеры закрыты, стенд работает, `botcount.txt` не менялся.
- Публикация/бэкапы: `VERSION` → `0.17.0-beta`; опубликованы GUI/CLI 2026/2025, руководства и HTML скопированы в портативники, `README.txt` обновлены. Бэкап до изменений — `BF-Launcher-src-20261228-0.16.1-beta`, `BF-Portable-Launcher-2026-20261228-0.16.1-beta`, `BF-Portable-Launcher-2025-20261228-0.16.1-beta`; после публикации — `BF-Launcher-src-20261228-0.17.0-beta`, `BF-Portable-Launcher-2026-20261228-0.17.0-beta`, `BF-Portable-Launcher-2025-20261228-0.17.0-beta`.

## 2026-12-28 · 0.17.1-beta — убрана служба «Клиент (BFUlauncher)» из профиля 2026
- Запрос пользователя: убрать из раздела «Службы» карточку «Клиент (BFUlauncher)», потому что клиент запускается из браузера (Battlelog).
- Решение:
  - из `ProfileCatalog.Build2026` удалено добавление службы `client` (`BFUlauncher.exe`); неиспользуемые ключи `svc.client.label` и `svc.client.desc` удалены из всех 7 языков;
  - в профиле 2025 служба `client` («BF Launcher») оставлена без изменений; ключ `svc.client2025.desc` сохранён;
  - в руководствах RU/EN для 2026 фраза про службу клиента заменена на «клиент запускается из браузера (Battlelog), отдельной службы для него нет»; HTML-руководство 2026 пересобрано и скопировано в портативник; `README.txt` обоих портативников обновлены.
- Проверка:
  - `dotnet build BF-Launcher.sln -c Release` — успешно;
  - `botstest` 184/184 (+1 проверка отсутствия `client` в профиле 2026, +1 проверка сохранения службы в профиле 2025, +7 проверок удаления ключей локализации), `transfertest` 50/50;
  - живой запуск 2026 после публикации: заголовок «Бета 0.17.1», счётчик «Службы 4 из 24» (было 25), в дереве страницы «Службы» карточки «Клиент (BFUlauncher)» нет; лаунчер 2026 оставлен открытым на странице «Службы» (PID 5352); CLI — `0.17.1-beta`. Стенд работает, игровые серверы остановлены, `botcount.txt` не менялся.
- Публикация/бэкапы: `VERSION` → `0.17.1-beta`; опубликованы GUI/CLI 2026/2025, руководство 2026 и HTML обновлены в портативнике. Бэкап до изменений — `BF-Launcher-src-20261228-0.17.0-beta`, `BF-Portable-Launcher-2026-20261228-0.17.0-beta`, `BF-Portable-Launcher-2025-20261228-0.17.0-beta`; после публикации — `BF-Launcher-src-20261228-0.17.1-beta`, `BF-Portable-Launcher-2026-20261228-0.17.1-beta`, `BF-Portable-Launcher-2025-20261228-0.17.1-beta`.

## 2026-12-28 · 0.17.2-beta — обновление бот-модов с GitHub (AltBotMod V35.5)
- Запрос пользователя: проверить на GitHub обновления бот-модов, которые используются в лаунчере, и обновить их.
- Проверка GitHub:
  - AltBotMod (`sumemailadress-eng/Battlefield-3-Bots---AltBotMod`): свежий `main` — Release 1.3 (V35.5 — Open Ground), 2026-12-27; локально был 35.2. В upstream снова `HUMAN_SLOTS_PER_TEAM 2`, поэтому при обновлении повторно применена правка 32×32.
  - Thugbot (`sumemailadress-eng/Battlefield-Hardline-Bots`): локальные `ThugbotCore.dll` и `xinput9_1_0.dll` совпадают с релизом V0.5; ветка `fix/primary-weapon-selection-on-spawn` расходится с `main` (ahead 4 / behind 37) и не бралась.
  - Project Phoenix (`sumemailadress-eng/Battlefield-Bad-Company-2-bot-mod---Project-Phoenix`): локальный `PhoenixAttach.exe` совпадает с релизом 3.1.1.
  - BF4 Battl4Bots (`SanDiegoLAN/BF4_BotMod`): последний публичный релиз 11-05-2026; локальная сборка `Bots for the BF4 server (13.12.26)` новее и оставлена.
- Решение:
  - пакет `C:\BF-Portable2026\Bots\Battlefield-3-BotsAltBotMod` обновлён до 35.5 (`mod.json` version `35.5`, описание Release 1.3 / V35.5 — Open Ground); `BotModCore.dll` пересобран с правкой 32×32 (SHA256 `25713E36C320877D0B709FE6FD47BD40F605EA218B3A2DE5783D2D40B398B235`), `xinput9_1_0.dll` — SHA256 `6A8DE3B4DFCC17E70F28FF4CAD596D946A33313887EA52F58FE07E72D54C21AA`; зеркало `Battlefield-3-Bots---AltBotMod-main` синхронизировано;
  - файлы мода применены в `C:\BF-Portable2026\Battlefield_3_Server` через лаунчер («Установить файлы»); заменённые файлы сохранены как `.launcher-bak`, настройки `BotMod` (`botcount.txt`, `enhanced.ini` и др.) не перезаписаны; бэкап прежнего пакета — `backups\bots-github-20261228\AltBotMod-35.2-before`, настройки — `...\BotMod-root-before`;
  - в локализациях всех 7 языков описание BF3-сервера обновлено с `AltBotMod V35.2` на `AltBotMod V35.5`; `VERSION` → `0.17.2-beta`; обновлены `README.md`, `CHANGELOG.md`, `docs/PLAN.md`, `README.txt` обоих портативников.
- Проверка:
  - `botstest` 184/184, `transfertest` 50/50;
  - живой запуск BF3 (`bf3-bots`) с временным `botcount=63`: в `BotMod_25300.log` — `enhanced: AltBotMod V35.5 - Open Ground`, RCON `serverInfo` — `63 64`, `director` — team=1 32/32, team=2 29/31 (всего 63 бота); сервер штатно остановлен, `botcount.txt` возвращён в 35;
  - опубликованы GUI/CLI 2026/2025, версия exe и CLI — `0.17.2-beta`; живой запуск 2026: заголовок «Бета 0.17.2», на вкладке «Боты» карточка BF3 показывает «AltBotMod V35.5 — …», статус «мод установлен», список «AltBotMod 35.5»; 2025 — заголовок «Бета 0.17.2»; лаунчеры закрыты, стенд работает.
- Публикация/бэкапы: `VERSION` → `0.17.2-beta`; после публикации — `BF-Launcher-src-20261228-0.17.2-beta` (94 файла, 2.2 MB), `BF-Portable-Launcher-2026-20261228-0.17.2-beta` (232 файла, 201.7 MB), `BF-Portable-Launcher-2025-20261228-0.17.2-beta` (232 файла, 201.7 MB); до изменений — релизные бэкапы 0.17.1-beta и `backups\bots-github-20261228`.
- Копия тестера `E:\Для тестера\BF-Portable2026`: синхронизирован пакет `Bots\Battlefield-3-BotsAltBotMod` (`mod.json` 35.5), обновлены установленные `Battlefield_3_Server\BotModCore.dll` (SHA256 `25713E36…`) и `xinput9_1_0.dll`; `BotMod\botcount.txt` не менялся (35); бэкап прежней версии — `backups\bots-github-20261228\AltBotMod-35.2-tester-before`; лаунчер в копии тестера остаётся 0.15.0-beta.

## 2026-12-28 · Очистка C:\BF-Portable2026 (без изменения версии лаунчера)
- Запрос пользователя: проверить портативник на лишний мусор и почистить; подтверждён безопасный набор.
- Сделано:
  - удалены логи и дампы игровых серверов BF3/BF4/BFH/BC2 (419 файлов, 876.5 МБ);
  - удалены неиспользуемые копии в XAMPP: `php5.6_backup`, `php7.4_new`, `phpMyAdmin.bak_485` (296.3 МБ; Apache использует `Xampp\php` и `Xampp\phpMyAdmin`);
  - удалены PDB-символы в `client files` (4 файла `BFUlauncher.pdb`, 132.4 МБ; `ClientFilesService` исключает `.pdb`), `blazeserver` (87 МБ) и `BF-Portable-Launcher` (100.2 МБ);
  - удалены старые `.launcher-bak` карты трассировки в `Battlefield_3_Server\BotMod_traces` (511 файлов, 87.4 МБ, резервные копии от AltBotMod 35.2).
- Не тронуты: `Data` игр, `Bots`, рабочие `BotMod_traces` (396 `.map`, 75.5 МБ), `Thugbot_nav`, `PhoenixNavcache`, `BotMod\installer`, `Xampp\htdocs`, архивы `Download`, `client files` без PDB, `.launcher-backups`, старые копии `BlazeServerU.exe` и логи активных Apache/MySQL.
- Итог: 12 272.8 МБ → 10 692.8 МБ, освобождено 1 580.0 МБ.
- Проверка: игровые серверы остановлены; стенд перезапущен (mysql/apache/blaze/bc2-emu работают), портал `http://localhost/` — HTTP 200, `bf-launcher-cli.exe selftest` — все проверки пройдены; лаунчеры и игровые серверы не запущены.