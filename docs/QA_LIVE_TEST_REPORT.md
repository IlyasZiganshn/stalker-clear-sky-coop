# QA & Live Test Report — Clear Sky Co-op

Дата: 2026-11-30, 14:43–15:47 MSK. Стенд: Windows x64, две независимые распаковки
`release\ClearSkyCoop_Player_Setup.zip`, два процесса `ClearSkyCoopGame.exe`,
loopback `127.0.0.1:27016`. Физический playtest на двух машинах не проводился.

## 1. Summary

| Проверка | Результат | Основание |
|---|---|---|
| Два независимых процесса, полная миссия без `-SkipIntro` | PASS | `7/7`: `peer_connected`, `lobby_opened_both`, `lobby_entered_gameplay`, `remote_dolls_spawned`, `cutscene_and_story_hooks_ok`, `joint_actions_synced`, `no_fatal_errors`; `local\screenshots\qa_live_full_campaign.log` |
| Запуск с задержанным гостем (60 с) | PASS для входа в лобби, FAIL для load barrier | loopback-прогон `7/7`, но ожидание привязано к Ready, а не к завершению загрузки уровня; `qa_live_delayed_guest.log` |
| Обмен предметами через USE/E | FAIL | Хук открывает окно обмена с remote doll, но transfer-опкода и репликации инвентаря нет; автоматический USE-sweep не показал окна обмена и не дал доказательства передачи |
| Синхронизация катсцен | PARTIAL | START/STOP и hide/restore dolls видны в логах обеих сторон; общего playback barrier нет |
| Host ждёт гостя, который не закончил загрузку | FAIL | Ready gate есть; automatic load-complete barrier отсутствует |
| Инвентарь executables | PARTIAL | Актуальные `ClearSkyCoopLauncher.exe` / `ClearSkyCoopGame.exe` есть; `Coop`, `Scope`, `Coop Sky` как отдельные exe не найдены; в трёх каталогах остались устаревшие 68 KB launcher-копии |
| Минимальный UI: создатель сессии + одна “лампа” | PASS | `Join <creator>` и `JoinLamp` проверены UIA; рендер без перекрытий; `1 passed` |

Общий вердикт по приёмке кооперативной функции: **FAIL**. Локальный игровой цикл подтверждён, но три целевых требования из чек-листа не закрыты, а двухмашинный playtest не выполнен.

## 2. Detailed bugs

### BUG-01 — Нет передачи предметов между игроками

- **Severity:** High
- **Repro:** Запустить host и client, войти в gameplay, подойти к remote doll, нажать USE (в проекте документирован как `F`; отдельного `DIK_E` обработчика нет), попытаться передать предмет.
- **Expected:** Переданный предмет появляется в инвентаре второго игрока и исчезает у первого; оба клиента видят одинаковое состояние.
- **Actual:** `CActor::ActorUse()` вызывает `CUIGameSP::StartCarBody(this, invOwner)` для remote doll (`engine\patches\0012-partner-interaction-and-exchange.patch:27-43`). В `coopnet\include\coopnet\coop_event.h` нет инвентарного opcode; docs прямо указывают, что инвентарь не синхронизируется. Живой USE-sweep с поворотом камеры и `F` не открыл окно обмена: partner был в 6 м, новых строк в логах и ошибок нет (`local\screenshots\qa_live_use_sweep.log`, `qa_use_sweep\contact_sheet.png`).
- **Note:** Ранее в проекте зафиксировано, что USE-хук убирает crash при открытии окна обмена (`docs\MEASUREMENTS.md:59`); это не доказывает transfer.

### BUG-02 — Нет общего barrier для начала и конца катсцены

- **Severity:** Medium
- **Repro:** Запустить host и client с Full Intro, дождаться `mar_intro_start`, сравнить логи.
- **Expected:** Оба игрока входят в катсцену только после mutual READY и синхронно выходят из неё.
- **Actual:** В логах обеих сторон есть `[coop_cutscenes] Cutscene started`, `coop: entered cutscene - ... COOP_CUTSCENE|START`, `coop: remote peer entered cutscene`, `[coop_cutscenes] Cutscene stopped`, `coop: exited cutscene - ... COOP_CUTSCENE|STOP`, `coop: remote peer exited cutscene`. Это локальные хуки и broadcast состояния, но `coop_cutscenes.script` не имеет общего playback barrier; `receive_cutscene_rpc()` в Lua не вызывается.
- **Impact:** При нормальном последовательном старте картинка совпадает, но при late join / разной скорости загрузки один игрок может начать раньше другого.

### BUG-03 — Host не ждёт завершения загрузки гостя

- **Severity:** High
- **Repro:** Запустить host, дождаться `UICoopLobby`, запустить client с задержкой 60 с; после появления обоих лобби отправить `ready 1` и `new_game`.
- **Expected:** Host не начинает миссию, пока client не загрузил уровень и не подтвердил готовность.
- **Actual:** `coop_lobby.script` блокирует старт до `all_players_ready()` и ручного Ready, но Ready не привязан к load-complete. Прогон с 60-секундной задержкой прошёл `7/7`, потому что тест сам ждал готовности обеих сторон; автоматического барьера загрузки нет. `can_party_transition()` существует без вызывающего кода. Порядок в логах: оба `UICoopLobby opened`, оба `Ready=true`, только затем `All players Ready -> Host starting New Game` и `Closing lobby`.
- **Impact:** Если гость отметит Ready до полной загрузки уровня, host может стартовать раньше.

### BUG-04 — Устаревшие копии лаунчера

- **Severity:** Medium
- **Repro:** Проверить `Get-FileHash` для всех `ClearSkyCoopLauncher.exe`.
- **Expected:** Одна актуальная версия лаунчера в repo/packaged runtime.
- **Actual:** Актуальные копии: `D:\projects\personal\Clear Sky - Coop\ClearSkyCoopLauncher.exe` и `bin\ClearSkyCoopLauncher.exe`, 516608 байт, SHA256 `07E7C79A…`. В `local\game-host`, `local\game-client` и `D:\Games\S.T.A.L.K.E.R. Clear Sky` лежат 68 KB копии с другими хэшами. Это может привести к запуску stale build из installed game.
- **Mitigation:** Пакет содержит актуальный launcher 516608 байт, SHA256 `7D5AF6B1D02753D...`; WARNING fallback в Settings/Host/Diagnostics позволяет заметить подмену.

## 3. Synchronization and timing notes

### USE / E exchange

- Текущий interaction key в проекте — `F`; отдельного `DIK_E` handler нет. В отчёте сохранено различие: пользовательское описание “pressing E” и фактическая документация проекта `F` (USE).
- USE-хук открывает стандартное `StartCarBody` окно с remote doll и возвращает управление; реального сетевого transfer-события нет.
- Живой sweep: 24 поворота камеры и `F` на каждом шаге, 0 новых строк в логах, 0 FATAL/LUA, окно обмена на скриншотах не появилось (`qa_live_use_sweep\contact_sheet.png`). Это означает, что сценарий не воспроизвёл прицеливание, но и не дал доказательства синхронной передачи.

### Cutscenes

- Full Intro без `-SkipIntro`: `7/7`, включая `[coop_tasks] Task given`, story-flag RPC, `[coop_cutscenes] Cutscene started` / `Cutscene stopped`.
- Host log: `Cutscene started` → `entered cutscene` → `remote peer entered` → `Cutscene stopped` → `exited cutscene` → `remote peer exited`.
- Client log: тот же START/STOP, при этом `Cutscene stopped` и `exited cutscene` идут после `remote peer exited`, что указывает на локальное распространение STOP, а не на общий барьер.
- Требуется добавить READY-барьер до START, если нужна гарантия синхронного воспроизведения.

## 4. Host–guest loading observations

- Тест с задержкой client 60 с: host process стартует первым, client — через 60 с (`test_coop_full_campaign.ps1:101-106`). Оба лобби открываются, оба Ready, затем старт; `7/7`.
- Host действительно не стартует до появления client и его Ready: в host log `UICoopLobby opened` → `HOST Ready=true` → `All players Ready` → `Closing lobby`.
- Это **Ready gate**, а не **load-complete barrier**. Гость может нажать Ready раньше завершения загрузки уровня; автоматической проверки `can_party_transition()` нет.

## 5. Executable launcher assessment

| Имя / путь | Размер | SHA256 | Вывод |
|---|---:|---|---|
| `ClearSkyCoopLauncher.exe` (repo root / `bin`) | 516608 | `07E7C79AB835D7791B398F7BF9D68CA1DD729DF236EDA3B920CE192DCF7C9B77` | Актуальный launcher после минимального UI |
| `release\ClearSkyCoop\ClearSkyCoopLauncher.exe` | 516608 | `7D5AF6B1D02753DAF5CCA073166B3D347F917E293226E77D54F49C6A3709DBB9` | Packaged launcher после пересборки ZIP |
| `ClearSkyCoopGame.exe` | 1403392 | `70418BFBD8D7EEAB3BC7623ED356D22992A4A1BC0111C366A14A0BAC6806DCCC` | Основной game executable, внутренний маркер `-coop_game`, где `OWN_EXE_HAS_MARKER True` |
| `xrEngine.exe` | 1402880 | `2252624419A7061F39A02FC4820CDD78AD47D2EF4A4850CF2EF4CF45CF00C3EF` | Явный fallback; не silent fallback |
| `local\game-host`, `local\game-client`, `D:\Games\S.T.A.L.K.E.R. Clear Sky` launcher | 68096 | разные | Устаревшие копии; stale launch risk |
| `Coop`, `Scope`, `Coop Sky` | — | — | Отдельных exe с такими именами не найдено |
| `D:\PO\X-Ray Multiplayer Extension\xrmpe-launcher.exe` | — | — | Вне проекта; только UX-референс, не используется |

Итоговый ZIP после правки UI: 71 запись, 0 `.pdb`, 24 247 670 байт,
`verify_release_zip.py` exit 0 (`local\screenshots\package_verify_minimal_ui.log`).

Launcher-specific findings:

- Session/Join flow использует UDP beacon 27015 и game port 27016; direct IP/IP:port/Invite Code сохранён.
- Собственный game exe приоритетнее `xrEngine.exe`; при отсутствии own exe UI явно показывает `Fallback exe`, `xrEngine.exe (FALLBACK - own exe missing)` и Host warning `WARNING: fallback xrEngine.exe - own game exe missing; use Deploy runtime`.
- Reflection/UIA контракты сохранены: `NavLobby`, `NavHost`, `NavSettings`, `NavDiag`, `JoinSelected`, `JoinLamp`, `DirectHostInput`, `DirectConnect`, `GenerateDiagZip`, `DeployModFiles`.
- E2E после минимального UI: `1 passed` (`local\screenshots\e2e_minimal_ui_layout_fix2.log`); рендер 4 страниц без overlap (`render_minimal_ui_layout_fix.log`).

## 6. Minimal UI verification

Использованы только кнопки/индикатор в рамках запрошенного минимума. Идеи позаимствованы из внешних референсов, без указания авторства: Unity `com.unity.services.samples.game-lobby` (список сессий и Ready-состояние), Photon Lobby UI (имя игрока и Join), IRT UI kit (кто создал/ведёт лобби и один статусный индикатор). Новые ассеты и декоративные элементы не добавлялись.

Wireframe lobby page:

```text
+ Sessions --------------------------------------------------+
| Game      | Host/creator | Map   | Players | Address      |
| QA session| QA_Host      | marsh | 1/2     | 127.0.0.1:...|
+------------------------------------------------------------+
| Name: [Ilyas] [Scan]                  [ > Join QA_Host ]   |
| | Idle                                                     |  <- одна лампа
+------------------------------------------------------------+
| Direct connection: Host [127.0.0.1] Port [27016] [Connect] |
+------------------------------------------------------------+
```

Состояния лампы: `Idle` — сессия не выбрана, серый маркер; `Join <creator>` — сессия выбрана, зелёный маркер. Кнопка JOIN показывает создателя выбранной строки; при отсутствии выбора деактивирована. Визуально проверено на `local\screenshots\launcher_page_lobby.png`; UIA-тест подтвердил `Join QA_Host` и `JoinLamp`.

Suggested changes без расширения объёма UI: сохранить текущий список как единственный источник creator name; не добавлять анимации/иконки/ready-кнопки в лаунчер, пока не будет запрошено; перенести необходимую Ready-индикацию в уже существующее in-game lobby.

## 7. Code / interface / design recommendations

1. **Inventory transfer:** добавить `COOP_INVENTORY` opcode в `coopnet\include\coopnet\coop_event.h`, событие с `net_id` владельца, GUID предмета, quantity, slot; применять на host авторитетно и рассылать ack; покрыть integration test на двух процессах.
2. **Cutscene barrier:** в `gamedata\scripts\coop_cutscenes.script` добавить `COOP_CUTSCENE|READY` от каждой стороны после инициализации sequencer; host broadcast START только после READY от всех; timeout и STOP-only-after-all-stopped.
3. **Load-complete gate:** вызывать `can_party_transition()` из lobby и привязать Ready/kick к `CActor::net_Spawn` или level-load complete; сбрасывать Ready при смене уровня.
4. **USE key:** явно документировать `F` как USE в INSTRUCTIONS; если требуется именно `E`, добавить отдельный binding в `ActorInput.cpp`, не меняя contents игры.
5. **Launcher hygiene:** удалить или quarantine 68 KB копии в `local\game-*`, installed game; добавить version/hash check при старте и блокировать stale launcher.
6. **Tests:** добавить E2E сценарии `inventory_transfer`, `cutscene_barrier`, `delayed_guest_ready` в `scripts\tests\coop`; сохранить two-process smoke как быстрый gate.
7. **Manual acceptance:** провести playtest на двух физических машинах и измерить RTT/полосу до объявления полного co-op геймплея подтверждённым.

## 8. Artifacts

- `local\screenshots\qa_live_full_campaign.log`
- `local\screenshots\qa_live_delayed_guest.log`
- `local\screenshots\qa_live_use_setup.log`, `qa_live_use_probe.log`, `qa_live_use_sweep.log`
- `local\screenshots\qa_use_sweep\contact_sheet.png`, `qa_live_use_exchange.png`
- `local\screenshots\e2e_minimal_ui_layout_fix2.log`
- `local\screenshots\render_minimal_ui_layout_fix.log`
- `local\screenshots\package_verify_minimal_ui.log`
- `local\screenshots\launcher_page_lobby.png`

Все изменения остаются незакоммиченными; commit/push/merge не выполнялись.
