# PcControl

Управление Windows-компьютером через Home Assistant, приложение в трее и Алису. Громкость, выбор аудиовыхода, активный медиаплеер и выключение ПК доступны через одну локальную службу.

Локальные команды от Яндекс Станции поступают по Matter через Matterbridge и не требуют облачной интеграции; через локальный Matter сейчас экспортируются две лампочки перемотки. Медиаплеер-ресивер, второй монитор, отложенное выключение и действие мгновенного выключения подключены через Yandex Smart Home и навык Yaha Cloud. Возможность распознавать голос без интернета зависит от модели Станции.

[Возможности](#возможности) · [Скриншоты](#скриншоты) · [Установка](#подготовка-и-запуск) · [API](#rest-api) · [Документация](#документация)

## Возможности

| Функция | Что доступно |
| --- | --- |
| Громкость | Изменение от 0 до 100%, включение и отключение звука |
| Аудиовыход | Выбор наушников, колонок и других активных устройств Windows |
| Медиаплеер | Следующий и предыдущий трек, пауза, продолжение воспроизведения |
| Перемотка | Назад/вперёд на 0–100 секунд через две лампочки; яркость задаёт число секунд |
| Серии | Системный следующий/предыдущий, если доступны; иначе поиск кнопки серии и медиадействия сайта в активной вкладке |
| Второй монитор | Отключение видеовыхода ASUS и восстановление сохранённой раскладки; кнопка показывает состояние Windows |
| Выключение ПК | Немедленное выключение, задержка до 24 часов и отмена запланированного выключения |
| Состояние | Имя компьютера, версия ОС, аудиоустройства и текущий медиасеанс |
| Home Assistant | REST API, сенсоры, медиаплеер и очереди команд |
| Алиса | Локальный Matter для лампочек перемотки, сценарии и медиаплеер с управлением монитором и выключением через Yandex Smart Home (Yaha Cloud) |

Отдельный навык Алисы для произвольных формулировок и параметризованных команд PcControl описан в [ALICE_PC_SKILL.md](ALICE_PC_SKILL.md). Он использует микрофон Станции и не зависит от выбранного аудиовыхода ПК.

Медиакоманды сначала адресуются плееру, который Windows выбрала текущим системным медиасеансом. Если сеанса нет или нужная системная кнопка недоступна, используется активная вкладка браузера. После попытки выполнения команда не повторяется другим способом. Приложению не нужно находиться на переднем плане. Для приостановки и продолжения используются `pause` и `play`; отдельная команда «Стоп плеера» удалена.

## Скриншоты

### Приложение Windows

<p align="center">
  <img width="802" height="489" alt="Приложение PcControl (Tray)" src="https://github.com/user-attachments/assets/96331fcc-e9dc-4382-a638-7d9fd6518605" />
</p>

### Панель Home Assistant

<p align="center">
  <img width="2548" height="1336" alt="Панель Home Assistant с устройствами в виде карточек" src="https://github.com/user-attachments/assets/a5a7e8ce-f923-4a09-9958-838a925e8d9b" />
</p>

### Дом с Алисой

<p align="center">
  <img width="32%" alt="Дом с Алисой — подключённые через шлюз устройства" src="https://github.com/user-attachments/assets/d89c6e10-8735-4053-ab70-d99c4f9908c9" />
  <img width="32%" alt="Дом с Алисой — управление и группировка" src="https://github.com/user-attachments/assets/ccf36ff7-0a12-49be-986b-fb8e1578699b" />
  <img width="32%" alt="Дом с Алисой — использование устройств" src="https://github.com/user-attachments/assets/ccfc9576-a8d9-411a-b598-3482fa0c8693" />
</p>


## Как это работает

```mermaid
flowchart TB
    Alice["Яндекс Станция / Дом с Алисой"] -->|Matter| Bridge["Matterbridge<br/>+ matterbridge-hass<br/>лампочки перемотки"]
    Alice -->|Yaha Cloud| YSH["Yandex Smart Home<br/>медиаплеер и управление ПК"]
    Bridge -->|WebSocket| HA["Home Assistant<br/>в Docker"]
    YSH -->|HTTPS/WebSocket| HA
    HA -->|REST API| Service["PcControl.Service"]
    Tray["Приложение<br/>в трее"] -->|Named Pipe| Service
    Service --> Windows["Звук и выключение<br/>Windows"]
    Service -->|Named Pipe| Agent["PcControl.MediaAgent"]
    Agent --> Player["Текущий<br/>медиаплеер"]
```

`PcControl.Service` работает как служба Windows и предоставляет API с авторизацией по Bearer-токену. Приложение в трее обращается к службе через локальный Named Pipe.

`PcControl.MediaAgent` запускается без окна в сеансе вошедшего пользователя. Он нужен для доступа к системным медиасеансам, недоступным службе в Session 0. Home Assistant и Matterbridge используются для управления из умного дома; приложение в трее может работать без них.

## Требования

| Компонент | Назначение |
| --- | --- |
| Windows x64 | Служба, приложение в трее и медиакомпонент; для медиасеансов нужна Windows 10 1809 или новее |
| .NET 9 SDK | Сборка и установка компонентов |
| Docker Desktop с Linux-контейнерами | Запуск Home Assistant; версия Windows должна соответствовать требованиям Docker Desktop |
| Node.js, совместимый с Matterbridge | Запуск моста непосредственно в Windows |
| Станция или хаб Яндекса с Matter | Управление через Алису; устройства должны находиться в одной домашней сети с рабочим локальным IPv6 |

Для установки службы и задач автозапуска нужны права администратора. Visual Studio можно использовать для работы с решением [PcControl.sln](PcControl.sln).

## Подготовка и запуск

### 1. Получить проект

```powershell
git clone https://github.com/rpo6oBLLjuk/PcControl.git
cd PcControl
dotnet restore .\PcControl.sln
dotnet build .\PcControl.sln --configuration Release
```

### 2. Настроить и установить службу

В [PcControl.Service/appsettings.json](PcControl.Service/appsettings.json) настройте `PcControl:AudioAliases` под свои аудиоустройства. Значение может содержать полный `DeviceId` или часть имени устройства; ключи `headphones` и `speakers` используются сценариями Home Assistant.

В PowerShell от администратора, из корня проекта:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\scripts\Set-PcControlServiceSecret.ps1
.\scripts\Install-PcControlService.ps1
Get-Service PcControl.Service
```

Первый скрипт запрашивает API-токен скрытым вводом и сохраняет его в машинной переменной `PcControl__ApiToken`. Тот же токен потребуется Home Assistant. Храните его вне `appsettings.json` и Git.

Установщик публикует службу в `publish/PcControl.Service`, включает её автозапуск и устанавливает `PcControl.MediaAgent` как задачу при входе пользователя. При обновлении существующие `appsettings*.json` в каталоге публикации сохраняются: настройки установленной службы меняйте там, затем перезапускайте службу.

Для открытия приложения в трее:

```powershell
dotnet run --project .\PcControl.Tray\PcControl.Tray.csproj --configuration Release
```

### 3. Подключить Home Assistant

Локальные `homeassistant/configuration.yaml` и `homeassistant/secrets.yaml` не входят в репозиторий. При первой установке создайте их самостоятельно.

В `homeassistant/secrets.yaml` укажите токен службы:

```yaml
pc_control_api_authorization: "Bearer YOUR_TOKEN"
```

Пакеты в [homeassistant/packages](homeassistant/packages) добавляют сущности Matter, медиаплеер Home Assistant и конфигурацию Yandex Smart Home. Медиапакет содержит собственные REST-команды, сенсоры и шаблонный медиаплеер; пакет `pc_control_yandex_media.yaml` экспортирует в Яндекс медиаплеер-ресивер, второй монитор, выключатель отложенного выключения и действие мгновенного выключения. В `whiteList` Matterbridge остаются только две лампочки перемотки. Настройка описана в [YANDEX_SMART_HOME.md](YANDEX_SMART_HOME.md).

<details>
<summary>Минимальный configuration.yaml для обоих пакетов</summary>

Если Home Assistant уже настроен, объедините эти разделы с существующими, сохранив свои интеграции и автоматизации.

```yaml
default_config:

homeassistant:
  packages: !include_dir_named packages

rest_command:
  pc_control_set_volume:
    url: http://host.docker.internal:39751/api/v1/audio/volume
    method: put
    headers:
      Authorization: !secret pc_control_api_authorization
      content-type: application/json
    payload: '{"volumePercent": {{ volume | int(0) }}}'

  pc_control_set_mute:
    url: http://host.docker.internal:39751/api/v1/audio/mute
    method: put
    headers:
      Authorization: !secret pc_control_api_authorization
      content-type: application/json
    payload: '{"isMuted": {{ is_muted | bool | lower }}}'

  pc_control_select_audio_device:
    url: http://host.docker.internal:39751/api/v1/audio/device
    method: put
    headers:
      Authorization: !secret pc_control_api_authorization
      content-type: application/json
    payload: '{"alias": {{ alias | to_json }}}'

  pc_control_shutdown:
    url: http://host.docker.internal:39751/api/v1/system/shutdown
    method: post
    headers:
      Authorization: !secret pc_control_api_authorization
      content-type: application/json
    payload: '{"delaySeconds": {{ delay_seconds | int(0) }}, "confirm": true}'

  pc_control_cancel_shutdown:
    url: http://host.docker.internal:39751/api/v1/system/shutdown/cancel
    method: post
    headers:
      Authorization: !secret pc_control_api_authorization
      content-type: application/json
    payload: '{}'

sensor:
  - platform: rest
    name: PC Control Audio
    resource: http://host.docker.internal:39751/api/v1/audio
    headers:
      Authorization: !secret pc_control_api_authorization
    value_template: "{{ value_json.volumePercent }}"
    unit_of_measurement: "%"
    json_attributes:
      - currentDeviceId
      - isMuted
      - devices
    scan_interval: 15

input_number:
  pc_control_shutdown_delay:
    name: Задержка выключения ПК
    min: 0
    max: 86400
    step: 1
    mode: box
    unit_of_measurement: "с"

script:
  pc_control_shutdown:
    alias: Выключить компьютер
    mode: single
    sequence:
      - action: rest_command.pc_control_shutdown
        data:
          delay_seconds: "{{ states('input_number.pc_control_shutdown_delay') | int(0) }}"
```

</details>

Запустите Docker Desktop, затем создайте и запустите контейнер из корня проекта:

```powershell
docker compose up -d
```

Home Assistant откроется по адресу [http://localhost:8123](http://localhost:8123). Медиакоманды доступны отдельными кнопками на панели управления ПК. Пакет `pc_control_media.yaml` добавляет сенсор состояния и скрипты команд; настройки голосовых фраз Intents описаны в [ALICE_INTENTS.md](ALICE_INTENTS.md).

Внутри контейнера API доступен по адресу `http://host.docker.internal:39751`. Если соединение не устанавливается, проверьте адрес прослушивания `PcControl:ApiUrl` и правила Windows Firewall для подключения из Docker Desktop. При необходимости задайте `http://0.0.0.0:39751`, ограничив доступ доверенной сетью.

Docker Desktop запускается согласно собственным настройкам. Служба раз в 5 секунд ожидает Docker Engine и запускает уже существующий контейнер `homeassistant`, если он находится в состоянии `created` или `exited`. Это также относится к контейнеру, остановленному вручную. Обработчик отключается через `PcControl:Docker:Enabled`.

### 4. Подключить Алису

Установите Matterbridge и плагин `matterbridge-hass` по [инструкции локального подключения](ALICE_LOCAL.md). В ней описаны настройка токена Home Assistant, сетевого интерфейса, автозапуска и сопряжения с Яндексом.

В конфигурации плагина выберите нужные сущности через `whiteList`. Сейчас в нём остались только две лампочки перемотки:

| Представление в Алисе | Сущность | Действие |
| --- | --- | --- |
| «Перемотай вперёд» | `light.pc_control_seek_forward` | Яркость 0–100 задаёт смещение в секундах вперёд |
| «Перемотай назад» | `light.pc_control_seek_backward` | Яркость 0–100 задаёт смещение в секундах назад |

Остальные сущности ПК перенесены в Yandex Smart Home и исключены из `whiteList`, чтобы не дублировать устройства. Прежние сущности Home Assistant сохранены для панели и скриптов YSH; сценарии в «Доме с Алисой» переведены на новые устройства и действия YSH с сохранением идентификаторов, названий, фраз и значков. После изменения `whiteList` перезапустите мост с тем же каталогом данных, сохранив сопряжение. Подробнее — [состояния и сенсоры](ALICE_LOCAL.md#состояния-и-сенсоры).

Удобные фразы задаются сценариями в «Доме с Алисой». Согласованные группы фраз и сохранённые иконки записаны в [pc_control_scenario_phrases.yaml](homeassistant/pc_control_scenario_phrases.yaml): пауза — 24 фразы в семи сценариях, продолжение — 14 в четырёх, следующая серия — 15 в пяти, предыдущая — 21 в шести, перемотка — 11 вперёд и 7 назад, колонки и наушники — по 8, выключение — 14, с задержкой — 18, отмена — 20, режим кино — 13, выход из него — 23. Префиксы `[ПК]`, `[Аудио]`, `[Обогреватель]` обозначают принадлежность сценариев с одним устройством; голосовые фразы и составные сценарии, включая кино, сохраняются. Сценарий `[Аудио] Пауза (1)` восстановлен с прежними фразами, уникальные фразы «Пауза 1» перенесены в `[Аудио] Пауза (4)`, сам «Пауза 1» удалён; `[Аудио] Следующая серия (1–2)` добавлены аналогом предыдущей серии, затем для `[Аудио]`, `[ПК]` и кино добавлены все недостающие группы фраз. Настройка медиакоманд описана в [MEDIA_CONTROLS.md](MEDIA_CONTROLS.md).

Для серий отдельно загрузите папку `browser-extension` как распакованное расширение Edge/Chrome и зарегистрируйте локальный хост: [инструкция](BROWSER_EPISODES.md). В расширении есть проверка поиска без нажатия. Если кнопка не найдена, используется стандартное медиадействие этой же вкладки. При неоднозначности либо отсутствии обоих способов переход отменяется.

### 5. Медиаплеер и управление ПК в «Доме с Алисой»

Установите компонент Yandex Smart Home и привяжите навык **Yaha Cloud** по инструкции [YANDEX_SMART_HOME.md](YANDEX_SMART_HOME.md). Пакет `pc_control_yandex_media.yaml` экспортирует медиаплеер `media_player.pc_control_computer` типа `media_device.receiver` (пауза/продолжение, громкость, mute, следующий/предыдущий трек, выбор источника «Колонки»/«Наушники»), выключатель `switch.pc_control_second_monitor` «Второй монитор», выключатель `switch.pc_control_shutdown_timer` «Выключение с задержкой» и действие `script.pc_control_matter_shutdown_now` «Выключить сразу». Выключатель отложенного выключения выключен по умолчанию, включён при запланированном выключении и отменяет его при выключении. В локальном Matterbridge остаются только две лампочки перемотки. Сценарии «Дома с Алисой» уже переведены на эти устройства YSH; `[Аудио] Пауза (1)` восстановлен, `[Аудио] Следующая серия (1–2)` добавлены, для `[Аудио]`, `[ПК]` и кино добавлены недостающие группы фраз. Подробности — в [YANDEX_SMART_HOME.md](YANDEX_SMART_HOME.md#сценарии-дома-с-алисой).

### Второй монитор

Переключатель `switch.pc_control_second_monitor` управляет видеовыходом ASUS VG27AQ1A. **Включён** — сигнал подаётся; **выключен** — выход отключён. Перед отключением сохраняется раскладка дисплеев, а включение восстанавливает её. Кнопка также доступна в Windows-приложении. Настройка другого монитора задаётся через `DeviceMatch` в `publish/PcControl.MediaAgent/monitor-settings.json`.

Отключение временное: PcControl не сохраняет его в постоянную конфигурацию Windows и не применяет повторно при запуске. После перезагрузки монитор может снова включиться; кнопка покажет фактическое состояние после запуска агента. Перезагрузка с отключённым монитором на этом ПК пока не проверялась. Если сохранённая раскладка после перезапуска или смены подключений больше не подходит, включите монитор через параметры экрана Windows; следующее отключение сохранит новый снимок.

При отключении Windows может переносить окна на другой экран. Подробности и пример карточки — в [MONITOR_CONTROL.md](MONITOR_CONTROL.md).

## Ограничения

- Плеер должен публиковать системный медиасеанс Windows и поддерживать выбранную команду. При отсутствии сеанса приложение не запускает музыку самостоятельно.
- Медиакомпонент обслуживает сеанс физической консоли вошедшего пользователя. Отдельные RDP-сеансы не поддерживаются.
- Локальный Matter не предоставляет медиакарточку: среди его поддерживаемых Яндексом типов нет медиаплеера. Медиаплеер и управление ПК доступны через облачный Yandex Smart Home (Yaha Cloud); без интернета и при недоступности Yaha Cloud остаются две локальные лампочки перемотки и панель Home Assistant. Поиск произвольного фильма или трека по тексту и управление питанием ПК через медиаплеер не реализованы.
- После выключения ПК служба, Home Assistant и мост на этом компьютере останавливаются. Включение компьютера голосом в проекте не реализовано.
- Для обнаружения Matter нужны общая домашняя сеть, mDNS и локальный IPv6. Изоляция клиентов или блокировка IPv6 VPN-приложением могут мешать подключению; диагностика описана в [ALICE_LOCAL.md](ALICE_LOCAL.md).

## REST API

Базовый адрес по умолчанию: `http://127.0.0.1:39751`. Все запросы требуют заголовок `Authorization: Bearer <токен>`.

| Метод | Путь | Назначение / тело запроса |
| --- | --- | --- |
| `GET` | `/api/v1/status` | Состояние компьютера и службы |
| `GET` | `/api/v1/audio` | Громкость, mute и устройства вывода |
| `PUT` | `/api/v1/audio/volume` | `{"volumePercent": 35}` |
| `PUT` | `/api/v1/audio/mute` | `{"isMuted": true}` |
| `PUT` | `/api/v1/audio/device` | `{"alias": "headphones"}` или `{"alias": "speakers"}` |
| `GET` | `/api/v1/media` | Текущий плеер, трек и поддерживаемые команды |
| `POST` | `/api/v1/media/command` | `{"command": "next"}`; также `previous`, `pause`, `play`, `play-pause`, `forward-30`, `backward-30`, `episode-next`, `episode-previous` |
| `POST` | `/api/v1/media/command` | `{"command": "backward", "seconds": 15}`; `forward` / `backward`, целое число секунд 0–100 |
| `GET` | `/api/v1/monitor` | Доступность и состояние видеовыхода второго монитора |
| `PUT` | `/api/v1/monitor` | `{"isEnabled": true}` — включить; `false` — отключить |
| `GET` | `/api/v1/system/shutdown` | Состояние выключения, запланированного через PcControl: `isScheduled`, `scheduledAtUtc` |
| `POST` | `/api/v1/system/shutdown` | `delaySeconds` от 0 до 86400 и `confirm: true` |
| `POST` | `/api/v1/system/shutdown/cancel` | Отмена запланированного выключения |

Пример чтения состояния из PowerShell:

```powershell
$headers = @{ Authorization = 'Bearer YOUR_TOKEN' }
Invoke-RestMethod -Uri 'http://127.0.0.1:39751/api/v1/status' -Headers $headers
```

## Структура проекта

```text
PcControl.Core/        Контракты и общая логика медиакоманд
PcControl.Service/     Служба Windows, REST API, звук и контроль контейнера
PcControl.MediaAgent/  Медиасеансы и управление монитором в сеансе пользователя
PcControl.Tray/        Приложение Windows Forms с иконкой в трее
PcControl.Tests/       Автоматические тесты
homeassistant/         Пакеты интеграции и локальная конфигурация HA
scripts/               Установка, обновление и запуск компонентов
browser-extension/     Поиск кнопок перехода между сериями в Edge/Chrome
publish/               Опубликованные сборки компонентов Windows
docker-compose.yml     Запуск Home Assistant
```

Локальные конфигурация и секреты Home Assistant, его база истории, журналы и файл блокировки исключены из отслеживания Git. Данные сопряжения Matterbridge хранятся отдельно, в `%LOCALAPPDATA%\PcControl\Matterbridge\data`.

## Разработка и проверка

```powershell
dotnet build .\PcControl.sln --configuration Release
dotnet test .\PcControl.Tests\PcControl.Tests.csproj --configuration Release
node --test .\scripts\tests\MatterWindowsNetwork.test.mjs
node --test .\scripts\tests\MatterState.test.mjs
node --test .\scripts\tests\NativeMatterState.test.mjs
node --test .\scripts\tests\EpisodeExtension.test.mjs
node --test .\scripts\tests\PageMediaActions.test.mjs
```

Тесты проверяют очередность медиакоманд, обработку неподдерживаемых действий, состояния переключателей, логику управления монитором, работу с состояниями Docker-контейнера, кэш аудиоустройств и совместимость mDNS с Windows. Тесты монитора используют подставной обработчик и не переключают реальные дисплеи. Эти проверки не вызывают выключение компьютера.

## Документация

- [Навык Алисы для PcControl](ALICE_PC_SKILL.md)

| Документ | Содержание |
| --- | --- |
| [Локальная интеграция с Алисой](ALICE_LOCAL.md) | Matterbridge, сеть Windows, сопряжение и автозапуск |
| [Медиаплеер и управление ПК в Яндекс Smart Home](YANDEX_SMART_HOME.md) | Yaha Cloud, медиаплеер-ресивер, второй монитор, выключение и отделение от локального Matter |
| [Управление медиаплеером](MEDIA_CONTROLS.md) | Архитектура медиакомпонента, команды и ограничения |
| [Лампочки перемотки](SEEK_LIGHTS.md) | Яркость 0–100 как число секунд назад/вперёд |
| [Голосовые сценарии Intents](ALICE_INTENTS.md) | Управление существующими кнопками из словаря голосовых фраз |
| [Серии в браузере](BROWSER_EPISODES.md) | Установка расширения, выбор вкладки и поиск элементов навигации |
| [Второй монитор](MONITOR_CONTROL.md) | Переключатель видеосигнала, восстановление раскладки и настройка целевого дисплея |
| [Служба Windows](WINDOWS_SERVICE.md) | Установка, настройка токена и удаление службы |
| [Home Assistant](HOME_ASSISTANT.md) | Аудиоустройства, REST-интеграция и настройка панели |
| [Mute и выключение](HOME_ASSISTANT_CONTROLS.md) | Примеры автоматизаций Home Assistant |
