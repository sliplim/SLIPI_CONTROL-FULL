# Автообновления SLIPI CONTROL

Приложение проверяет обновления в GitHub Releases репозитория `sliplim/SLIPI_CONTROL-FULL`. Публикация запускается тегом вида `v0.2.44`; workflow собирает подписанный NSIS-установщик и `latest.json`.

## Однократная настройка секрета

1. Открой в GitHub `SLIPI_CONTROL-FULL → Settings → Secrets and variables → Actions`.
2. Нажми **New repository secret**.
3. Имя секрета: `TAURI_SIGNING_PRIVATE_KEY`.
4. В значение вставь целиком содержимое локального файла `outputs/SLIPI_UPDATER_PRIVATE/slipi-control-updater.key` из рабочей папки Codex.
5. Сохрани секрет. Не добавляй этот файл в репозиторий, ZIP с исходниками или сообщения.

Ключ не защищён паролем, поэтому `TAURI_SIGNING_PRIVATE_KEY_PASSWORD` добавлять не нужно. Потеря ключа означает, что уже установленные копии не смогут проверять будущие обновления. Храни резервную копию отдельно и безопасно.

## Выпуск версии

Перед релизом одинаково обнови версию в `Cargo.toml` (`[workspace.package]`) и `apps/slipi/package.json`, добавь запись в `CHANGELOG.md`, затем создай и отправь тег, совпадающий с версией. Например:

```powershell
git tag v0.2.45
git push origin v0.2.45
```

GitHub Actions соберёт установщик, подпишет его ключом из секрета и создаст GitHub Release с установщиком и `latest.json`. Существующие установки смогут увидеть обновление только если они были собраны с текущим публичным ключом и endpoint из `apps/slipi/src-tauri/tauri.conf.json`.

## Важно

- Установщик для первого скачивания — `SLIPI_CONTROL_x64-setup.exe` из последнего GitHub Release.
- Загрузка исходников через **Add file / Upload files** сама по себе не запускает сборку. Workflow публикации срабатывает на отправленный тег `v*`.
- Публичный ключ хранится в `tauri.conf.json`; приватный ключ остаётся в GitHub Actions Secret и в отдельной локальной резервной копии.
