# Установка PcControl.Service как Windows-службы

Скрипты требуют PowerShell, запущенный **от имени администратора**.

## Установка

Из корня репозитория:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\scripts\Install-PcControlService.ps1
```

Скрипт:

- публикует `PcControl.Service` в `publish\PcControl.Service`;
- регистрирует службу `PcControl.Service`;
- включает автоматический запуск;
- настраивает перезапуск после сбоя;
- запускает службу.

## Секрет API

User Secrets используются только в режиме разработки. Для Windows-службы задайте токен в системном окружении:

```powershell
.\scripts\Set-PcControlServiceSecret.ps1
Restart-Service PcControl.Service
```

Скрипт запрашивает токен в скрытом поле и не сохраняет его в репозитории.

Проверка службы:

```powershell
Get-Service PcControl.Service
Get-EventLog -LogName Application -Source PcControl.Service -Newest 20
```

## Удаление

```powershell
.\scripts\Uninstall-PcControlService.ps1
```

Папка `publish` при этом не удаляется.

## Важная проверка аудио

Windows-служба обычно запускается от `LocalSystem` в Session 0. После установки нужно проверить:

1. `GET /api/v1/audio`;
2. получение списка устройств;
3. изменение громкости;
4. смену устройства;
5. mute.

Если служба не видит аудиоустройства интерактивного пользователя, аудиоуправление потребуется вынести в Tray-компонент, а службу оставить координатором и API для Home Assistant.
