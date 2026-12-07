# Mute и выключение в Home Assistant

Добавьте эти блоки в существующий `homeassistant/configuration.yaml`.

```yaml
rest_command:
  pc_control_set_mute:
    url: http://host.docker.internal:39751/api/v1/audio/mute
    method: put
    headers:
      Authorization: !secret pc_control_api_authorization
      content-type: application/json
    payload: '{"isMuted": {{ is_muted | bool | lower }}}'

  pc_control_shutdown:
    url: http://host.docker.internal:39751/api/v1/system/shutdown
    method: post
    headers:
      Authorization: !secret pc_control_api_authorization
      content-type: application/json
    payload: '{"delaySeconds": {{ delay_seconds | int(0) }}, "confirm": true}'

input_boolean:
  pc_control_mute:
    name: PcControl без звука
```

Добавьте в существующий список `json_attributes` REST-сенсора атрибут `isMuted`.

Для применения mute добавьте автоматизацию:

```yaml
automation:
  - id: pc_control_apply_mute
    alias: PcControl — применить режим без звука
    mode: restart
    trigger:
      - platform: state
        entity_id: input_boolean.pc_control_mute
    condition:
      - condition: template
        value_template: >-
          {{ states('sensor.pc_control_audio') not in ['unknown', 'unavailable'] and
             is_state('input_boolean.pc_control_mute', 'on') != state_attr('sensor.pc_control_audio', 'isMuted') }}
    action:
      - action: rest_command.pc_control_set_mute
        data:
          is_muted: "{{ is_state('input_boolean.pc_control_mute', 'on') }}"
```

Для немедленного выключения используйте действие `rest_command.pc_control_shutdown` с данными:

```yaml
delay_seconds: 0
```

Для выключения через 5 минут:

```yaml
delay_seconds: 300
```

Операция выключения также требует `confirm: true` внутри REST-команды и не принимает повторную команду, пока предыдущая ожидает выполнения.
