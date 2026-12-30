# Загрузка SLIPI CONTROL на GitHub

## Через GitHub Desktop

1. Распакуйте этот архив.
2. Откройте репозиторий SLIPI CONTROL в GitHub Desktop и нажмите **Show in Explorer**.
3. Скопируйте содержимое папки `SLIPI_CONTROL_RUST` из архива в папку репозитория. Подтвердите замену совпадающих файлов.
4. В GitHub Desktop проверьте список изменений. Укажите описание, например `Build SLIPI CONTROL Rust app`, и нажмите **Commit to rust-migration** (или текущую ветку).
5. Нажмите **Push origin**. Если GitHub Desktop показывает **Publish branch**, нажмите его, чтобы опубликовать ветку.
6. На GitHub откройте **Actions** и дождитесь успешного запуска **SLIPI CONTROL Rust Build**.
7. В завершившемся запуске скачайте artifact `SLIPI_CONTROL_x64`. Внутри ZIP находится `SLIPI_CONTROL.exe`.

## Что собирает workflow

Workflow устанавливает Node.js и pnpm, собирает интерфейс React/Vite и затем выполняет `cargo build --locked --release -p slipi-control`. В artifact помещается собранный SLIPI CONTROL, без отдельного `norbanner.exe`.

Локально исходники также собраны командой `cargo build --release -p slipi-control`; интерфейс собран `pnpm build`. ZIP из раздела **Code → Download ZIP** — это исходники, а запускаемый exe скачивается из artifact успешного запуска Actions.
