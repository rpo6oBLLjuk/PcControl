# Медиаплеер и управление ПК в Яндекс Smart Home

Локальный Matter через Matterbridge сейчас экспортирует только две лампочки перемотки. Остальные функции ПК вынесены в отдельную интеграцию [Yandex Smart Home](https://github.com/dext0r/yandex_smart_home) через облачный навык **Yaha Cloud**: медиаплеер-ресивер «Компьютер», переключатель второго монитора, выключатель отложенного выключения и действие мгновенного выключения.

Оба пути независимы:

- локальный Matter и сопряжение Matterbridge сохраняются; в его `whiteList` остались только `light.pc_control_seek_forward` и `light.pc_control_seek_backward`;
- Yandex Smart Home экспортирует `media_player.pc_control_computer`, `switch.pc_control_second_monitor`, `switch.pc_control_shutdown_timer` и `script.pc_control_matter_shutdown_now`;
- перенесённые в Yandex Smart Home сущности исключены из `whiteList`, чтобы не дублировать устройства в приложении;
- при недоступности Yaha Cloud остаются локальные лампочки перемотки и панель Home Assistant.

## Что экспортируется

### Медиаплеер «Компьютер»

В Home Assistant создаётся шаблонный медиаплеер `media_player.pc_control_computer`. Он читает существующие сенсоры `sensor.pc_control_media` и `sensor.pc_control_audio`, поэтому не создаёт новых фоновых запросов к PcControl. Опрос остаётся прежним: раз в 15 секунд; после команды сенсор обновляется сразу и один раз через 500 мс.

В `pc_control_yandex_media.yaml` для него заданы:

- тип `media_device.receiver`;
- явный набор функций: `volume_mute`, `volume_set`, `next_previous_track`, `select_source`, `play_pause`;
- отключённый выбор номера канала: `support_set_channel: false`;
- источники `input_source`: `one` → «Колонки», `two` → «Наушники».

| Возможность | Реализация |
| --- | --- |
| Воспроизведение и пауза | `play` / `pause` через очередь `script.pc_control_media_command` |
| Следующий и предыдущий трек | `episode-next` / `episode-previous`: системный плеер Windows, затем резервный путь через расширение браузера |
| Громкость 0–100 | `script.pc_control_audio_command`, операция `volume` |
| Mute | `script.pc_control_audio_command`, операция `mute` |
| Выбор источника | «Колонки» и «Наушники» по псевдонимам `speakers` и `headphones`; `script.pc_control_computer_source` и аудиоочередь |
| Выбор номера канала | Отключён: `support_set_channel: false` |

Выбор источника проверен на реальном переключении: «Наушники» → «Колонки» → «Наушники». Состояние в Home Assistant обновилось сразу после команды, воспроизведение осталось на паузе. Метаданные (`media_title`, `media_artist`, `app_id`) заполняются для Home Assistant из текущего системного медиасеанса; Yandex Smart Home не передаёт их как отдельные свойства устройства.

### Второй монитор

`switch.pc_control_second_monitor` экспортируется как выключатель `switch` с именем **«Второй монитор»**. Включённое состояние означает активный видеовыход ASUS; выключение снимает сигнал, включение восстанавливает сохранённую раскладку. Состояние читается из `sensor.pc_control_monitor` раз в 15 секунд и обновляется сразу после команды. Подробности — в [MONITOR_CONTROL.md](MONITOR_CONTROL.md).

### Выключение ПК

`script.pc_control_matter_shutdown_now` экспортируется как действие `type: other` с именем **«Выключить сразу»**. Это действие только на включение (`on_off` без чтения и отчёта состояния): оно вызывает `rest_command.pc_control_shutdown` с `delay_seconds: 0` и не считывает и не изменяет задержку на панели Home Assistant.

`switch.pc_control_shutdown_timer` — шаблонный выключатель **«Выключение с задержкой»**:

- по умолчанию выключен;
- включён, пока `sensor.pc_control_shutdown` равен `scheduled`, то есть пока выключение запланировано через PcControl;
- включение запускает `script.pc_control_matter_shutdown`, использующий задержку с существующей панели Home Assistant;
- выключение отменяет запланированное выключение через `script.pc_control_matter_cancel_shutdown`.

Это реальные команды завершения работы Windows. При проверке их не запускали, чтобы не выключать компьютер.

## Файлы

| Путь | Назначение |
| --- | --- |
| `homeassistant/packages/pc_control_media.yaml` | Сенсор медиасеанса, очередь команд, шаблонный `media_player.pc_control_computer` и скрипт выбора источника |
| `homeassistant/packages/pc_control_matter.yaml` | Существующие скрипты и очередь звука, используемые панелью, сценариями и Yandex Smart Home |
| `homeassistant/packages/pc_control_monitor.yaml` | Сенсор, выключатель и очередь команд второго монитора |
| `homeassistant/packages/pc_control_state.yaml` | Сенсоры аудиосостояния и запланированного выключения |
| `homeassistant/packages/pc_control_yandex_media.yaml` | Фильтр Yandex Smart Home, тип `media_device.receiver`, сущности YSH и шаблонный выключатель отложенного выключения |
| `homeassistant/custom_components/yandex_smart_home/` | Установленный компонент Yandex Smart Home; исключён из Git, как и компоненты `yandex_station` |

Для интеграции используется Yandex Smart Home `1.1.3` и Home Assistant `2026.12.0`. Компонент устанавливается в `homeassistant/custom_components/yandex_smart_home` из релиза проекта. После установки компонента требуется перезапуск Home Assistant. Пакеты подхватываются общей директивой `packages` в `homeassistant/configuration.yaml`.

В пакете `pc_control_yandex_media.yaml` заданы:

- `filter.include_entities`: `media_player.pc_control_computer`, `switch.pc_control_second_monitor`, `switch.pc_control_shutdown_timer`, `script.pc_control_matter_shutdown_now`;
- для медиаплеера — тип `media_device.receiver`, перечисленные функции, запрет выбора канала и режимы `input_source`;
- для монитора и отложенного выключения — `type: switch`;
- для мгновенного выключения — `type: other`;
- шаблонный `switch.pc_control_shutdown_timer` со состоянием по `sensor.pc_control_shutdown`.

В `whiteList` Matterbridge остались только две лампочки перемотки. Прежние сущности Home Assistant не удалены: они нужны панели и используются скриптами Yandex Smart Home. Старые сценарии в «Доме с Алисой», привязанные к исключённым Matter-сущностям, нужно перевести на новые устройства и действия Yandex Smart Home вручную в приложении; автоматически сценарии не пересоздаются.

## Подключение через Yaha Cloud

Запись интеграции Yandex Smart Home создаётся мастером Home Assistant и хранится в локальной директории `.storage`, которая не входит в Git. В мастере выбираются:

1. тип подключения **Облачное** (Yaha Cloud);
2. способ выбора сущностей **yaml**;
3. псевдонимы записей можно оставить включёнными.

Для привязки навыка откройте Home Assistant → **Настройки** → **Устройства и службы** → **Yandex Smart Home** → кнопка настроек (шестерёнка) → **Cloud credentials**. Там показаны ID экземпляра, пароль и одноразовый код OTP. Не публикуйте эти значения и не добавляйте их в репозиторий.

В приложении «Дом с Алисой»:

1. Откройте раздел умного дома → добавление устройства → навык **Yaha Cloud**.
2. На странице привязки введите OTP и данные экземпляра, если они запрошены.
3. После привязки обновите список устройств навыка. В нём должны появиться **«Компьютер»**, **«Второй монитор»**, **«Выключение с задержкой»** и действие **«Выключить сразу»**.
4. Если карточка не появилась сразу, запустите обновление устройств в навыке ещё раз.

После привязки проверьте безопасные действия: состояние воспроизведения, громкость, mute и выбор источника. Переключение источника и трека меняет реальный вывод и воспроизведение ПК. Команды выключения запускайте только намеренно.

## Отключение и повторная настройка

Чтобы убрать сущности из Яндекса, отвяжите навык **Yaha Cloud** в приложении «Дом с Алисой» и удалите запись Yandex Smart Home в Home Assistant. Локальный Matter, сопряжение Matterbridge и две лампочки перемотки при этом не затрагиваются. Если запись интеграции удалена, её можно снова создать тем же мастером; параметры фильтра и устройства берутся из `homeassistant/packages/pc_control_yandex_media.yaml`.

## Проверка

Проверены синтаксис конфигурации Home Assistant, перезагрузка `template` и `yandex_smart_home`, диагностика YSH и реальное переключение источника медиаплеера с восстановлением исходного выхода. Диагностика подтвердила тип `media_device.receiver`, функции `input_source`, `volume`, `channel`, `mute`, `pause`, а также типы и состояния `switch.pc_control_second_monitor`, `switch.pc_control_shutdown_timer` и `script.pc_control_matter_shutdown_now`. Команды выключения при проверке не вызывались.

Matterbridge перезапущен с прежним каталогом данных без сброса сопряжения; `whiteList` уменьшен с 13 до 2 записей, и мост показывает только две лампочки перемотки. Проверка новых карточек и сценариев в самом приложении «Дом с Алисой» требует обновления списка устройств навыка пользователем.
