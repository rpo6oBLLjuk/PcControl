# Home Assistant и PcControl

## 1. Подготовка службы PcControl

Псевдонимы задаются в `PcControl.Service/appsettings.json`:

- `headphones` — наушники;
- `speakers` — колонки.

Значением может быть стабильный `DeviceId` или фрагмент имени устройства. Для текущих устройств используются фрагменты имени:

- `Razer Barracuda X 2.4`;
- `Realtek HD Audio 2nd output`.

Если имя устройства изменится, замените значение в конфигурации. Службу после этого нужно перезапустить.

API-токен службы задаётся через User Secrets:

```powershell
dotnet user-secrets set "PcControl:ApiToken" "YOUR_TOKEN" --project .\PcControl.Service
```

User Secrets используются только при запуске в `Development`. Для Windows-службы в рабочем режиме задайте секрет в окружении службы, например из PowerShell от имени администратора:

```powershell
[Environment]::SetEnvironmentVariable("PcControl__ApiToken", "YOUR_TOKEN", "Machine")
```

После изменения переменной перезапустите Windows-службу. Не добавляйте токен в `appsettings.json` или Git.

## 2. Запуск Home Assistant в Docker Desktop

Включите автоматический запуск Docker Desktop в его настройках.

Из корня решения выполните:

```powershell
New-Item -ItemType Directory -Force .\homeassistant
Copy-Item .\homeassistant\configuration.yaml.example .\homeassistant\configuration.yaml
Copy-Item .\homeassistant\secrets.yaml.example .\homeassistant\secrets.yaml
notepad .\homeassistant\secrets.yaml
docker compose up -d
```

В `secrets.yaml` замените `REPLACE_WITH_THE_SAME_API_TOKEN` на тот же токен, который задан для `PcControl.Service`.

Контейнер использует политику `restart: unless-stopped`, поэтому Docker Desktop восстановит Home Assistant после перезапуска.

Откройте Home Assistant по адресу `http://localhost:8123`.

## 5. Управление с главного экрана

После копирования `configuration.yaml.example` и перезапуска Home Assistant появятся:

- `input_number.pc_control_volume` — громкость от 0 до 100;
- `input_select.pc_control_audio_output` — `speakers` или `headphones`;
- `sensor.pc_control_audio` — текущее состояние аудио.

Автоматизации будут отправлять изменения в PcControl и синхронизировать состояние обратно.

Для добавления карточки скопируйте содержимое `homeassistant/pc_control_dashboard.yaml.example` через UI:

1. Откройте панель **Обзор**.
2. Откройте меню `?` ? **Редактировать панель**.
3. Нажмите **Добавить карточку** ? **Ручная настройка**.
4. Вставьте содержимое файла карточки и сохраните.

## 3. Проверка доступа контейнера к PcControl

Проверьте из контейнера:

```powershell
docker exec homeassistant python -c "import urllib.request; print(urllib.request.urlopen('http://host.docker.internal:39751/api/v1/audio').status)"
```

Ожидаемый результат — `200`. Если соединение отклоняется, API службы нужно слушать на адресе, доступном Docker Desktop, например через переменную окружения `PcControl__ApiUrl` со значением `http://0.0.0.0:39751`. В этом случае доступ к порту необходимо ограничить правилом Windows Firewall только локальным Docker/host-трафиком.

## 4. Доступные REST-команды

- `GET /api/v1/audio` — список устройств, псевдонимы, громкость и активное устройство;
- `PUT /api/v1/audio/volume` с телом `{"volumePercent": 0..100}`;
- `PUT /api/v1/audio/device` с телом `{"alias": "headphones"}` или `{"alias": "speakers"}`.

Все запросы требуют заголовок `Authorization` из `secrets.yaml`.

Пример вызова из Home Assistant:

```yaml
service: rest_command.pc_control_set_volume
data:
  volume: 35
```

```yaml
service: rest_command.pc_control_select_audio_device
data:
  alias: headphones
```
