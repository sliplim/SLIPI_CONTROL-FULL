# SLIPI CONTROL v13

Windows 10/11 x64 desktop utility for game profiles, crosshair overlays, capture, performance monitoring and PC maintenance.

## Primary navigation
The main window now exposes six destinations:

1. **Главная / Home** — system overview and quick actions.
2. **Игры / Games** — detected games, library and game profiles.
3. **Прицел / Crosshair** — existing crosshair library, editor and overlay.
4. **Клипы / Clips** — replay capture, manual recording, screenshots and one shared gallery.
5. **Мониторинг / Monitoring** — hardware sensors, diagnostic information and system tools.
6. **Настройки / Settings** — Windows optimization, cleanup, personalization, history, hotkeys, language and general settings.

Existing feature pages have been grouped under these destinations rather than discarded. The crosshair subsystem and existing user-data locations are retained.

## Capture
The Clips page combines replay saving, manual recording, screenshots, capture quality/audio settings and a shared gallery. The gallery opens with the four newest MP4/PNG/JPG/JPEG items and can be switched to the full library. Items support opening, revealing in Explorer and recycle-bin deletion; videos also support trimming to a new copy. Replay duration supports 15 seconds through 5 minutes. Accurate replay export uses the measured buffer duration and re-encodes the selected time range; FFmpeg is required for replay processing and trimming.

## Games and crosshair
Games includes the existing detected-game library and profile workflows. Crosshair retains the existing library, custom categories, layered editor, animation, JSON import/export, PNG export, backups and overlay. The overlay may not appear over exclusive fullscreen; use borderless windowed mode where supported.

## Monitoring and settings
Monitoring displays available hardware sensor readings and diagnostics. Sensor availability depends on the hardware and permissions; unsupported readings are not fabricated. Settings contains hotkeys, language selection, Windows maintenance, cleanup, personalization, history, update and startup options.

## Localization
Russian is the default language. English translations are stored centrally in `lang/en.json`; language selection is persisted and the UI translation converter updates bound and discovered text. The output/diagnostic panel also uses the shared converter so translated dynamic messages are not left outside the localization pass. Hardware names, game titles, process names, paths and third-party/system-provided text remain in their original form by design. Any new user-facing message must be added to `lang/en.json` or use the bilingual `L(ru, en)` helper.

## Interface
The application uses a restrained black/graphite and violet palette, shared card and control styles, consistent navigation states, and a larger responsive desktop layout. The six top-level destinations are retained; legacy tools remain grouped under Settings or Monitoring. The Crosshair page and its editor/library/overlay implementation are intentionally left intact.

## Установка и обновление
Скачайте `SLIPI_CONTROL_Setup.exe` из раздела Releases. Дальше программа сама предлагает новые версии.
Для автообновления репозиторий должен быть открытым (Public).

## Сборка
GitHub Actions собирает установщик после каждой загрузки в ветку main.
Локально: установите .NET 10 SDK, запустите `build.bat`, затем соберите `installer.iss` в Inno Setup.

## Ограничения
- Температуре процессора нужны права администратора и драйвер PawnIO. Набор датчиков зависит от железа.
- Службы Windows и часть действий требуют прав администратора.
- Живых графиков за 5 и 30 минут пока нет.

Журнал ошибок: `%LOCALAPPDATA%\SLIPI CONTROL\log.txt`


See `CHANGELOG_v13_ultimate.md` for the latest UI and navigation changes. A Windows/.NET 10 SDK build is required to validate compilation and runtime behavior.

## Разделы
Главная, Игры, Прицел, Клипы, Мониторинг, Настройки (общие, персонализация, оптимизация, очистка, история).

Меню: Главная, Игры, Прицел, Клипы, Мониторинг (с историей), Персонализация (панель, Dock, виджеты, темы), Оптимизация (с очисткой), Настройки.
