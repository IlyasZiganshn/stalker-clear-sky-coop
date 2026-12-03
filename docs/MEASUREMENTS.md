# Замеры

Цифры, полученные на живом клиенте, а не оценки. Появляются с M1.

## Шаблон записи

| Дата | Сборка | Сценарий | Клиентов | RTT / потери | Полоса на клиента | CPU сервера | Заметки |
|---|---|---|---|---|---|---|---|
| 2026-11-20 | Debug, `coopnet_snap two 3000` | 32 сущности, interest 70/85 м, loopback | 2 | ~23 мс / 0% | ~5,7 КБ/с rx, ~0,5 КБ/с tx | — | у каждого 17 видимых сущностей; 46 снапшотов (2 полных, 44 дельты), 0 отклонённых |
| 2026-11-20 | Debug, `coopnet_snap two 5000` | то же, 5 с | 2 | ~22 мс / 0% | ~5,7 КБ/с rx, ~0,5 КБ/с tx | — | 79 снапшотов (2 полных, 77 дельт), 0 отклонённых |
| 2026-11-20 | Debug, `coopnet_move local 600` | симуляция: лаг 4 тика, 600 тиков 60 Гц | 1 | 67 мс (модель) / снапшоты −14% | — | — | 172 снапшота, 28 потеряно, 1 коррекция 0,093 м, финальная ошибка 0 м |
| 2026-11-20 | Debug, `coopnet_move local 3600` | то же, 60 с | 1 | 67 мс (модель) / снапшоты −14% | — | — | 1029 снапшотов, 171 потерян, 1 коррекция 0,093 м, финальная ошибка 0 м |
| 2026-11-20 | Debug, `coopnet_snap two 3000` | 32 сущности, interest 70/85 м, loopback | 2 | ~20 мс / 0% | ~1,5 КБ/с rx, ~0,5 КБ/с tx | — | `net_id` из рукопожатия (1000/1001), у клиентов 17 и 21 видимая сущность, 47 снапшотов, 0 отклонённых |
| 2026-11-20 | Debug, `coopnet_move two 3000` | UDP loopback, 60 Гц ввод ×3, 20 Гц снапшоты | 2 | ~30 мс / 0% | ~1,4 КБ/с rx, ~3,9 КБ/с tx | — | 47 снапшотов, 0 отклонённых; коррекции ≤ 0,004 м; пройдено 5,4 м; интерполяция чужого актёра: 185 кадров, шаг ≤ 0,138 м |
| 2026-11-20 | Debug, `coopnet_move two 5000` | то же, 5 с | 2 | ~22 мс / 0% | ~1,4 КБ/с rx, ~3,9 КБ/с tx | — | 79 снапшотов, 0 отклонённых; коррекции ≤ 0,006 м; пройдено 6,1 м; интерполяция: 315 кадров, шаг ≤ 0,171 м |
| 2026-11-20 | Debug, `server 27116` + `net_sim relay … 40 2` + `client 27117 5000` | 32 сущности, 80 мс RTT модели, 2% потерь | 1 | ~145 мс / 2% | ~9,1 КБ/с rx, ~0,5 КБ/с tx | — | 72 снапшота (2 полных, 70 дельт), 0 отклонённых. До перехода дельт на ack-базу в этом же сценарии было 22 отклонённых |
| 2026-11-20 | Debug, `server 27136` + `net_sim relay … 80 5` + `client 27137 8000` | 32 сущности, 160 мс RTT модели, 5% потерь | 1 | ~239 мс / 5% | ~8,7 КБ/с rx, ~0,5 КБ/с tx | — | 109 снапшотов (6 полных, 103 дельты), 0 отклонённых; полные — только при отставании ack > 20 тиков |
| 2026-11-20 | Debug, `coopnet_move server 27156` + два `net_sim relay … 40 2` + два `client` | 2 клиента, 80 мс RTT модели и 2% потерь на плечо, 6 с | 2 | ~116–135 мс / 2% | ~1,3 КБ/с rx, ~9,8 КБ/с tx | — | 86–90 снапшотов, 0 отклонённых; коррекции ≤ 0,006 м; интерполяция 353–362 кадра, шаг ≤ 0,25 м; 4 прогона подряд зелёные |
| 2026-11-20 | Debug, `coopnet_chat server 27166` + два `net_sim relay … 40 2` + два `client` | прикладные сообщения `C_CHAT`, 40 мс задержки и 2% потерь на плечо | 2 | ~80 мс модели / 2% | — | — | каждый клиент получил все 5 строк второго, malformed 0; control-канал с ретрансмиссией довёз всё |
| 2026-11-20 | Debug, `coopnet_world server 27176` + два `net_sim relay … 40 2` + два `client` | трансформы игроков `C_PLAYER` 10 Гц + `C_WORLD`, 4 с | 2 | ~135–140 мс / 2% | — | — | alpha получил 33 состояния bravo (z 137,9 м), bravo — 32 состояния alpha (x 37,2 м), malformed 0; оба видят `l01_escape` и часы сервера; путь закреплён в `coopnet_world_relay` |
| 2026-11-20 | Debug, `coopnet_spawn local 3000` | `C_SPAWN`: спавн хоста и напарника, loopback | 2 | ~21 мс / 0% | — | — | каждый клиент отправил 1 блоб, получил 2 (хост 8 байт, напарник 9 байт), malformed 0 |
| 2026-11-20 | Debug, `coopnet_spawn server 27186` + `net_sim relay … 40 2` + `client 27187` | `C_SPAWN`, поздний гость получает известные спавны | 1 | ~131 мс / 2% | — | — | клиент получил блоб хоста (8 байт), malformed 0; закреплено в `coopnet_spawn_relay` |
| 2026-11-22 | Release x64, `test_coop_level.ps1`, два экземпляра на одной машине | игра, `l01_escape`, `all/single/alife/new`, две копии игры | 2 | loopback | — | — | загрузка уровня ~25 с; сессия и рукопожатие переживают загрузку, спавн-блоб 442 байта у каждой стороны, куклы созданы с game id 61440; без `-nogameintro` мир после загрузки стоит на катсцене и куклы не появляются |
| 2026-11-22 | Release x64, `test_coop_motion.ps1` | `net_sim relay` 40 мс delay (80 мс RTT), 2% потерь, игра, `marsh` | 2 | 80 мс / 2% | — | — | веха v0.1: скриптованный ввод клиента (`coop_drive`), хост симулирует куклу в мире: перемещение 2,07 м (упёрся в стену базы), зафиксированы присед (`0x0011`), прыжок (Y: 4,79 -> 5,45 м, `0x0080`), спринт (`0x1001`); 10/10 проверок зелёные |
| 2026-11-22 | Release x64, `test_coop_dump.ps1` | игра, `marsh`, `all/single/alife/new`, сравнение дампов объектов | 2 | loopback | — | — | выгрузка 50 первых объектов уровня: 50/50 (100,0%) совпадение по Game ID, секциям и координатам (расхождение 0,000 м) между хостом и клиентом; Game ID детерминированы на старте локации |
| 2026-11-22 | Release x64, `test_coop_reconnect.ps1` | игра, `marsh`, обрыв клиента (SIGKILL) -> таймаут хоста -> деспавн -> реконнект | 2 | loopback | — | — | 8/8 проверок зелёные: хост обнаружил обрыв (`peers 1 -> 0`), кукла удалена без краша (`game id 61440`); клиент переподключился, принят хостом (`peers 0 -> 1`), кукла пересоздана (`game id 61441`); изоляция `bind_stalker` исключила затирание `db.actor` в Lua; отключен `SIO_UDP_CONNRESET` в `coopnet/net.cpp` |
| 2026-11-22 | Release x64, `test_coop_saveload.ps1` | игра, `marsh`, `save` хоста -> создание .sav -> `load` хоста -> респавн куклы | 2 | loopback | — | — | 10/10 проверок зелёные: сейв 1,1 МБ создан; `load` завершён за 1,8 с; кукла очищена через `remove_objects` и пересоздана на перезагруженном уровне (`game id 61440`); клиент пережил перезагрузку хоста без дисконнекта; куклы исключены из сохранения (`net_SaveRelevant`) |
| 2026-11-22 | Release x64, `test_coop_level_transition.ps1` | игра, `marsh` -> `escape` (`jump_to_level`), синхронный переход двух клиентов | 2 | loopback | — | — | 10/10 проверок зелёные: хост перешёл на `escape` через `coop_cmd.txt`; клиент отследил смену локации хоста через `C_WORLD`, выполнил синхронный переход, оба клиента загрузили уровень `escape`, сессия не оборвалась, куклы деспавнились и пересоздались на новой локации (`game id 61441`) |
| 2026-11-22 | Release x64, `test_coop_partner_hud_motion.ps1` | игра, `marsh`, живой тест двух копий: подключение, HUD напарника, анимации | 2 | loopback | — | — | 11/11 проверок зелёные: спавн кукол (`game id 61440`); привязка HUD метки `mp_friend_location` на миникарту и КПК; 3D рендер индикатора над головой (`coop::OnRender`: ник + `[HP: 100%]`); перемещение куклы 1,96 м; подтверждены анимации приседа (`0x0011`), прыжка (`0x0080`) и спринта (`0x1001`); масштабирование friendly fire 50% |
| 2026-11-23 | Release x64, патчи 0010-0012, live 2-player session | Болота, `marsh`, тест взаимодействия 'F', плавность интерполяции куклы, сюжет | 2 | loopback | — | — | 11/11 проверок зелёные: куклы созданы (`game id 61440`); перемещение 2,11 м; многовыборочная интерполяция `PlayerInterpolator` (буфер 16 сэмплов, 80 мс задержки, синхронизация capsule yaw и нулевой скорости ph-контроллера); устранен вылет при нажатии 'F' (перехват `ActorUse` на `StartCarBody`, безопасная инициализация `UICharacterInfo`); снят флаг `-nogameintro` для активации сюжетной линии и вступительных катсцен |

RTT на loopback отражает шаг циклов демо, а не сеть; полоса — «грязные» дельты без
сжатия, до оптимизаций M1. Цифры на живом клиенте появятся с игровой проверкой.

## Что мерить обязательно

- полоса снапшотов и ввода на клиента при разном количестве NPC в кадре;
- RTT 0 / 50 / 100 / 200 мс и потери 0 / 1 / 5% — поведение предсказания;
- время загрузки локации и длительность общей паузы при переходе;
- CPU сервера на средней локации (Кордон, Свалка, Тёмная долина) с 4 клиентами.

## Как мерить

`tools/net_sim` (M1) для искусственных задержек и потерь, счётчики движка в оверлее,
дамп трафика для разбора. Замеры «на глаз через интернет» не считаются.

## 4. Замеры синхронизации заданий, катсцен и прицеливания (M2)

Дата: 2026-11-23  
Стенд: 2 экземпляра OpenXRay x64 Release (`local/game-host` и `local/game-client`)

| Параметр | До исправления | После исправления | Результат |
|---|---|---|---|
| Размер очереди RPC (`incomingRpcs`) | 128 сообщений (дроп инфопорций при коннекте) | 4096 сообщений | 100% инфопорций и заданий доставлены без потерь |
| Синхронизация заданий (сюжетные / скриптовые) | Рассинхрон, краш при XML проверке | Хуки `CRandomTask` / `CGeneralTask` + safe XML lookup | Задания синхронно выдаются и завершаются у обоих игроков |
| Отображение куклы в катсценах | Кукла стояла внутри камеры | Перехват в `renderable_Render` / `ShadowGenerate` | Кукла полностью скрыта во время синематика |
| Позиционирование после катсцены | Кукла оставалась на месте входа | Авто-телепорт на 1.2 м сбоку от игрока (`COOP_TELEPORT`) | Напарник сразу появляется рядом |
| Синхронизация ориентации и прицеливания | Передавался только Yaw; оружие и торс смотрели прямо | Передаются Yaw и Pitch; привязаны `Orientation`, `UnaffectedOrientation`, `cam_Active` | Полное соответствие направления взгляда и прицела оружия |
| Взаимодействие на 'F' с куклой | Вылет `ai().alife().objects().object(id)` | `CUIGameSP::StartCarBody` с `invOwner` | Открывается окно обмена предметами без крашей |
| Unit-тесты (`coopnet_tests.exe`) | 195/195 pass | 195/195 pass (включая Pitch wire roundtrip и interp) | 100% OK |

## 5. Финальная сборка и проверка player package (2026-11-30)

Стенд: Windows x64, две независимые распаковки
`release\ClearSkyCoop_Player_Setup.zip`, изолированный runtime `coop_game\`,
собственный `ClearSkyCoopGame.exe`; сеть — loopback. Это локальная проверка
двух процессов, не замена playtest’а на двух машинах.

| Проверка | Результат | Лог / артефакт |
|---|---|---|
| Сборка движка Release x64 | exit 0; `OWN_EXE_HAS_MARKER True`; размер own exe 1 403 392 байт; patch `0018` applying/reverse-check чистый | `local\screenshots\package_release_lobbyfix.log` |
| Состав ZIP | 71 запись, 0 `.pdb`, `DEBUG_ENTRIES []`, все обязательные файлы на месте | `local\screenshots\package_release_lobbyfix_verify.log` |
| Исправление шрифта лобби в ZIP | `LOBBY_FONT_FIX_IN_ZIP True`, debug-маркеров нет | тот же лог верификации |
| Свежая распаковка и deploy | два каталога, `ISOLATED_READY:...` для хоста и клиента | `C:\Users\user\AppData\Local\Temp\opencode\package_lobbyfix_smoke` |
| Точные аргументы лаунчера | host `-cs -nointro -force_flushlog -exec "coop_listen 27016 Player; start server(all/single/alife/new)"`; join `-cs -nointro -force_flushlog -exec "coop_connect 192.168.1.10:27016 Tester; start server(all/single/alife/new)"` | `local\screenshots\lobby_final_lobbyfix.log` |
| Launcher self test / lobby discovery | `LAUNCHER SELF TESTS PASSED`, `LOBBY DISCOVERY TEST PASSED`, exit 0 | `local\screenshots\selftest_final_lobbyfix.log`, `lobby_final_lobbyfix.log` |
| UI 100 / 150 / 200% | все четыре страницы отрисованы, `OVERLAP` и `PrintWindow failed` отсутствуют | `local\screenshots\render_final_lobbyfix_100.log` и `_150`, `_200`; PNG `launcher_page_*.png` |
| Контраст | `Ink/BgRoot=16,09`, `Ink/BgPanel=13,87`, `InkDim/BgPanel=9,29`, `InkFaint/BgPanel=5,87`, `AccentSignal/BgPanel=7,03`, `AccentHazard/BgPanel=6,78`, `AccentAlert/BgPanel=4,69`, `OnAccent/AccentSignal=8,29`, `OnAccent/AccentHazard=8,00` | все пары ≥ 4,5:1 |
| UIA E2E | `1 passed`, exit 0; предупреждение `Windows fatal exception: 0x8001010d` из UIA на результат не влияет | `local\screenshots\e2e_final_lobbyfix.log` |
| Handshake на свежем ZIP | `host listening`, `host sees peer`, `client joined` — 3/3 | `local\screenshots\ingame_package_lobbyfix.log` |
| Уровень на свежем ZIP | handshake + `host doll`, `client doll` — 5/5 | `local\screenshots\coop_level_package_lobbyfix.log` |
| Полный локальный цикл `-SkipIntro` | 7/7: `peer_connected`, `lobby_opened_both`, `lobby_entered_gameplay`, `remote_dolls_spawned`, `cutscene_and_story_hooks_ok`, `joint_actions_synced`, `no_fatal_errors` | `local\screenshots\campaign_package_lobbyfix.log` |
| Кнопка **Start game** в GUI | own exe в `coop_game`; команда `-cs -nointro -force_flushlog -exec "coop_listen 27016 GuiSmoke; start server(all/single/alife/new)"`; в логе `-coop_game`, хост на 27016 и открытое лобби; процесс отвечает | `local\screenshots\gui_start_final_lobbyfix.log` |
| Архив после правки инструкций | 71 запись, 0 `.pdb`, `DEBUG_ENTRIES []`, own exe marker и lobby fix на месте; хэши `ClearSkyCoopGame.exe`, `xrEngine.exe`, `xrGame.dll`, `xrNetServer.dll` совпадают с собранными бинарниками; RU/EN-инструкции различают локальный цикл и два ПК | `local\screenshots\package_release_instructions_final.log`, `package_verify_instructions_final.log` |
| E2E после последней сборки лаунчера | `1 passed`, exit 0 | `local\screenshots\e2e_instructions_final.log` |
| Свежая распаковка после правки инструкций | deploy на обе копии; handshake 3/3; полный локальный цикл 7/7 | `local\screenshots\ingame_final_instructions.log`, `campaign_final_instructions.log` |

Причина вылета лобби: `CUIEditBox` чата создавался без шрифта и падал при
`ShowDialog(true)`. Исправление `self.edit_chat:SetFont(GetFontLetterica16Russian())`
после `Init(...)` внесено в `gamedata\scripts\coop_lobby.script` и в копию
внутри `coop_game\gamedata`. Проверка `5_cutscene_and_story_hooks_ok` в режиме
`-SkipIntro` теперь смотрит живые хуки и настоящий story-flag RPC, а не
пропущенную вступительную задачу/катсцену; без `-SkipIntro` старая проверка
сохранена.

RTT и пропускную способность на двух физических машинах не измеряли: все
сетевые тесты выше идут через loopback. Co-op геймплей считается
предварительно проверенным только локально; обязательный ручной playtest
на двух машинах ещё не проведён.

## 6. Финальный пакет собственного входа (2026-11-30, 08:58–09:05 MSK)

Стенд тот же: Windows x64, loopback, две независимые распаковки финального
`release\ClearSkyCoop_Player_Setup.zip`. В пакет входят нативный
`ClearSkyCoopGame.exe` со внутренним маркером `-coop_game`, собственные DLL
движка и Lua-слой; лаунчер предпочитает own exe, а `xrEngine.exe` оставлен
только как явно помеченный fallback.

| Проверка | Результат | Лог / артефакт |
|---|---|---|
| Итоговый ZIP после минимального UI | 24 247 670 байт, 71 запись, 0 `.pdb`, `DEBUG_ENTRIES []`, все обязательные файлы, `OWN_EXE_HAS_MARKER True`, `OWN_EXE_SIZE 1403392`, packaged launcher 516608 байт SHA256 `7D5AF6B1D02753D...` | `local\screenshots\package_verify_minimal_ui.log` |
| Происхождение бинарников | SHA256 (первые 16 hex) `ClearSkyCoopGame.exe 70418bfbd8d7eeab`, `xrEngine.exe 2252624419a7061f`, `xrGame.dll f14f10308f0947c3`, `xrNetServer.dll 2e10…`; совпадают со сборкой `engine\src\bin\x64\Release` и `coop_game\bin\x64`, отличаются от установленной игры | проверка хэшей в сессии |
| Собственное меню из ZIP | `DIFFICULTY` записал `gd_stalker`; `NEW CO-OP CAMPAIGN` создал хост на 27016 и открыл `UICoopLobby`; на свежей распаковке `LOAD SAVED GAME` и `SETTINGS` открыли штатные диалоги (`ui_load_dialog`, `ui_mm_opt_*`); нет `LUA error` / `FATAL ERROR`, порт берётся из command line или `coop_host_port` | `local\screenshots\own_menu_fresh_zip.log`, `own_menu_ui_probe.log`, `package_menu_load_final.log`, `package_menu_settings_final.log`, `package_menu_load_after_enter.png`, `package_menu_settings_after_enter.png` |
| Полный intro-цикл | 7/7 без `-SkipIntro`: `peer_connected`, `lobby_opened_both`, `lobby_entered_gameplay`, `remote_dolls_spawned`, `cutscene_and_story_hooks_ok`, `joint_actions_synced`, `no_fatal_errors` | `local\screenshots\campaign_own_menu_fullintro.log`, `campaign_final_fallback_fullintro.log` |
| Полный цикл `-SkipIntro` на финальном ZIP | 7/7 | `local\screenshots\campaign_final_fallback.log` |
| Handshake на финальном ZIP | `host listening`, `client joined`, `host sees peer` — 3/3 | `local\screenshots\ingame_final_fallback.log` |
| Точные аргументы | host `-cs -nointro -force_flushlog -exec "coop_listen 27016 Player; start server(all/single/alife/new)"`; join `-cs -nointro -force_flushlog -exec "coop_connect 192.168.1.10:27016 Tester; start server(all/single/alife/new)"` | `argcheck_fallback_warning` |
| Лаунчер | self test и lobby discovery exit 0; UIA E2E `1 passed`; рендер четырёх страниц на 100/150/200% без перекрытий | `selftest_fallback_warning.log`, `lobby_fallback_warning.log`, `e2e_fallback_warning.log`, `render_fallback_warning_*.log` |
| Manifest и firewall | `coop_host_port` пишется вместе с `coop_lobby_mode`; UDP-правила открывают 27015, выбранный host-порт и direct-порт | `launcher\src\Core\SessionLauncher.cs`, `launcher\src\UI\MainForm.cs` |
| Явный fallback в UI | диагностика показывает `GAME EXE : xrEngine.exe (FALLBACK - own exe missing)`; Settings показывает `Fallback exe` и текст `own game exe missing`, Host после старта показывает `WARNING: fallback xrEngine.exe - own game exe missing; use Deploy runtime` | `local\screenshots\fallback_ui_probe.log`, `fallback_settings_probe.log`, `fallback_host_probe.log`, `fallback_host_warning.png` |
| Предупреждение E2E | `Windows fatal exception: 0x8001010d` в UIA не влияет на результат: `1 passed`, exit 0 | `local\screenshots\e2e_fallback_warning.log` |

Полный intro-прогон подтверждён только на двух процессах одной машины.
Ручной playtest на двух физических машинах и замеры RTT/полосы в реальной
сети ещё не проводились; они остаются обязательными. На этом основании полный
co-op геймплей не объявляется подтверждённым. Все изменения остаются
незакоммиченными.

Итоговый аудит в 09:54 MSK: `git -C engine\src apply --reverse --check
..\patches\0018-coop-game-exe.patch` exit 0, `git diff --check` exit 0
(только предупреждения LF/CRLF), `verify_release_zip.py` exit 0, активных
процессов лаунчера/игры 0, незакоммиченных файлов 83. Лог:
`local\screenshots\final_audit_0948.log`.
