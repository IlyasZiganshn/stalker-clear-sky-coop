# Stalker Clear Sky: Coop

**[English](README.md) | [Русский](README.ru.md)**

Кооперативная платформа для совместного прохождения сюжетной кампании **S.T.A.L.K.E.R.: Clear Sky 1.5.10** (2–4 игрока), построенная на собственном сетевом слое `coopnet` (C++20 / UDP), наборе патчей к **OpenXRay**, синхронизированном Lua-слое и отдельном лаунчере **Clear Sky Tactical PDA** для Windows.

---

## Обзор и возможности

| Компонент | Назначение |
|---|---|
| `coopnet/` | Автономная библиотека C++20: UDP-транспорт, надёжные/ненадёжные каналы, рукопожатие, дельта-снапшоты, измерение RTT, предсказание движения и интерполяция акторов. |
| `engine/` | Воспроизводимая очередь патчей (`engine/patches/*.patch` + `engine/patches/files/`) поверх зафиксированного коммита OpenXRay (`engine/upstream.txt`), включая собственный `ClearSkyCoopGame.exe` (`xrEngine.exe` остаётся fallback). |
| `gamedata/scripts/` | Наш Lua-слой кооператива и своё главное меню (`coop_main_menu.xml`, `ui_main_menu.script`, `coop_main_menu.script`): синхронизация заданий (`coop_tasks.script`), блокировка диалогов (`coop_dialogs.script`), кат-сцены (`coop_cutscenes.script`) и внутриигровое лобби (`coop_lobby.script`). |
| `launcher/` | Лаунчер на C# WinForms (`ClearSkyCoopLauncher.exe`) с четырьмя плоскими контрастными вкладками (`Sessions`, `Host co-op session`, `Settings`, `Diagnostics`), поиском серверов в LAN, развёртыванием изолированного runtime и сбором диагностики. |
| `tools/` и `scripts/` | Симулятор сети (`net_sim`), автономные тесты `coopnet`, сборщик релизов и автотесты с запуском двух окон игры. |

### Реализованные игровые системы (на уровне кода; ручной playtest не пройден)
- **Авторитарный сервер (Host)**: прямое UDP-подключение, автоматический спавн напарников, интерполяция позиций и анимаций, проверка совпадения уровня.
- **Кооперативное взаимодействие**: напарник на миникарте и в мире (ник и индикатор здоровья), ослабленный урон по своим, подъём раненого союзника, общая синхронизация сюжетных заданий, инфопоршней, диалогов и кат-сцен.
- **Внутриигровое предыгровое лобби (`coop_lobby.script`)**: выбор облика (скина) персонажа выполняется **непосредственно внутри игры** (не в лаунчере), после чего каждый игрок нажимает **`Ready`**. Смена скина сбрасывает статус **`Ready`**. Если на хосте есть сохранение — отображается только кнопка **`Continue`**; если сохранений нет — отображаются обе кнопки **`Continue`** и **`New Game`**. Хост не может начать матч, пока все игроки не нажмут **`Ready`**.

Системы реализованы в коде. Запуск собственного меню проверен smoke-тестом; полный кооперативный сценарий требует ручного playtest’а на двух машинах (см. [docs/TESTING.md](docs/TESTING.md)).

---

## Правовая рамка и требования

- **Репозиторий не содержит оригинальных ресурсов GSC Game World.** Игровые архивы (`.db*`/`.xdb`), текстуры, модели, уровни и звуки не распространяются.
- Для игры каждому участнику требуется **лицензионная копия S.T.A.L.K.E.R.: Clear Sky (версия 1.5.10, Steam / GOG / диск)**.
- Проект является некоммерческой фанатской модификацией в соответствии с [Fan Content Creation Guidelines](https://www.gsc-game.com/guidelines/) GSC Game World.

### Системные требования
- **ОС**: Windows 10 / 11 (64-bit)
- **Игра**: S.T.A.L.K.E.R.: Clear Sky 1.5.10
- **Сеть**: локальная сеть (LAN), виртуальная сеть (Radmin VPN, ZeroTier, Hamachi, WireGuard) или проброс портов (`27016` UDP / `27015` UDP broadcast)

---

## Установка и запуск (для игроков)

1. Распакуйте релиз мода (или соберите из исходников по инструкции ниже).
2. Запустите **`ClearSkyCoopLauncher.exe`**.
3. Откройте вкладку **Settings**, проверьте путь к установленной игре S.T.A.L.K.E.R.: Clear Sky и нажмите **Deploy runtime**. В статусе должно быть **Isolated runtime ready**. Изолированный рантайм запускается через **`ClearSkyCoopGame.exe`**; `xrEngine.exe` остаётся только как fallback. Если Windows блокирует игру, нажмите **Firewall**.
4. В собственном меню игры используйте **`NEW CO-OP CAMPAIGN`**, **`LOAD SAVED GAME`** или **`SETTINGS`**. Меню — наш Lua/XML-слой, а не штатный `ui_mm_main.xml`; его открытие проверено smoke-тестом, но геймплей ещё требует ручного playtest’а.
5. **Хост (Создатель игры)**: откройте вкладку **Host co-op session**, укажите ник и UDP-порт (`27016`), нажмите **Start game**. Для игры через Интернет/VPN отправьте напарнику **Copy invite code** или **Copy IP**.
6. **Клиент (Напарник)**: откройте вкладку **Sessions**, введите ник, выберите найденного хоста и нажмите **Join game**. Для прямого подключения укажите IP и порт хоста, затем нажмите **Connect**.
7. Если обе стороны дошли до внутриигрового лобби, каждый игрок выбирает скин и нажимает **`Ready`**, после чего хост запускает **`Continue`** или **`New Game`**. Без двухмашинного playtest’а этот шаг не считается подтверждённым.

Подробная инструкция и чек-лист ручного playtest’а: [docs/INSTALL.md](docs/INSTALL.md).

---

## Сборка и тестирование из исходников

### 1. Сборка и тестирование `coopnet` (без установленной игры)
Требуются **Visual Studio 2022 / Build Tools** (MSVC C++20), **CMake >= 3.25** и **Ninja**:

```powershell
./scripts/build.ps1 -Test
```

Команда собирает библиотеку `coopnet`, утилиты (`coopnet_tests`, `coopnet_echo`, `coopnet_snap`, `coopnet_move`, `coopnet_chat`, `coopnet_world`, `coopnet_spawn`, `net_sim`) и прогоняет тесты `ctest`.

### 2. Сборка и проверка лаунчера
Требуется .NET Framework 4.8 / Roslyn `csc.exe`:

```powershell
./launcher/build.ps1
./ClearSkyCoopLauncher.exe --test-lobby
```

### 3. Сборка пропатченного движка OpenXRay
```powershell
./engine/fetch.ps1   # скачивает зафиксированный коммит OpenXRay в engine/src/
./engine/apply.ps1   # копирует coopnet/ + engine/patches/files/ и применяет патчи
./engine/build.ps1   # восстанавливает зависимости и собирает Release x64
```

Подробнее о сборке: [docs/BUILD.md](docs/BUILD.md) и [engine/README.md](engine/README.md).

---

## Структура репозитория

```text
.
├── .github/workflows/   GitHub Actions CI (тесты coopnet + сборка и тест лаунчера)
├── coopnet/             Автономная библиотека C++20 (сетевой транспорт, снапшоты, тесты)
├── docs/                Архитектура, протокол, роадмап, сборка, установка и тестирование
├── engine/              Фиксированный апстрим OpenXRay и патчи (без engine/src в git)
├── gamedata/            Только наши Lua-скрипты кооператива (без ассетов GSC)
├── launcher/            C# WinForms-лаунчер Clear Sky PDA (`src/Core`, `src/Net`, `src/UI`)
├── scripts/             Скрипты сборки/деплоя/упаковки, `dev/` утилиты и `tests/` (`relay`, `launcher`, `coop`)
└── tools/               Симулятор сети и консольные тест-утилиты coopnet
```

---

## Документация

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — архитектура и интеграция с движком
- [docs/PROTOCOL.md](docs/PROTOCOL.md) — формат UDP-пакетов и снапшотов
- [docs/ROADMAP.md](docs/ROADMAP.md) — этапы разработки (M0–M6)
- [docs/BUILD.md](docs/BUILD.md) — тулчейн и инструкции по сборке
- [docs/INSTALL.md](docs/INSTALL.md) — руководство пользователя по установке и запуску
- [docs/TESTING.md](docs/TESTING.md) — автоматическое и ручное тестирование
- [docs/MEASUREMENTS.md](docs/MEASUREMENTS.md) — замеры сетевых параметров и производительности

---

## Вклад в проект и лицензия

Будем рады вашим Pull Request и баг-репортам! Перед отправкой изменений ознакомьтесь с [CONTRIBUTING.md](CONTRIBUTING.md) и [Code of Conduct](CODE_OF_CONDUCT.md).

Проект распространяется под лицензией [MIT License](LICENSE).
