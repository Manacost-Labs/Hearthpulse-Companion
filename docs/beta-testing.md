# Как проверить тестовую сборку Hearthpulse

[Стабильная версия для Windows, macOS и Linux](https://github.com/Manacost-Labs/Hearthpulse-Companion/releases/latest) остаётся доступной независимо от тестирования. Закрытую сборку выдаёт команда тестирования. Не устанавливайте её поверх основной.

1. Закройте трекер, включая значок в трее. Сохраните копию папки данных, которую можно открыть из настроек. Сохранённые повторы из «Документов» скопируйте отдельно. Никому не передавайте копию профиля.
2. Распакуйте архив **Portable** в новую папку. Для Mac подберите arm64 для Apple Silicon или x64 для Intel. Не переносите файл настроек с основной учётной записью для проверки первого запуска.
3. Выберите язык. Проверьте обнаружение игры и состояние журналов. После изменения логов перезапустите Hearthstone. Импорт старых матчей можно пропустить. Выберите панели и масштаб. Помощник драфта Арены по умолчанию выключен.
4. В «Настройки → О приложении» выберите Stable, Beta или Nightly и нажмите кнопку проверки обновлений. Stable проверяется первым. Beta и Nightly дополнительно показывают уведомление о соответствующем тестовом выпуске. Закрытые артефакты GitHub Actions в эту ленту не входят.
5. Если что-то пошло не так, запишите версию, ОС, режим, ход, ожидаемое и фактическое поведение. «Сообщить о проблеме» сохраняет локальный архив. Проверьте его перед передачей. Игровые логи добавляйте только при необходимости и с согласия владельца. Отправка обратной связи выполняется отдельно.
6. Для возврата закройте Portable и откройте исходную стабильную копию. Выбор Stable отключает уведомления о тестовых сборках. Само переключение не меняет установленную версию.

На macOS функции, зависящие от чтения памяти игры, недоступны. На Linux отдельные форматы пакетов обновляются вручную. Windows может показать SmartScreen, а macOS не имеет нотариализации. Сверяйте происхождение файла и контрольную сумму.

## Локальная проверка восстановления для разработчика

Закройте приложение. Укажите реальные пути к профилю и двум **новым** папкам в приватном каталоге.

```sh
python3 tools/dev/beta_profile.py "$PROFILE" "$BACKUP"
python3 tools/dev/beta_profile.py "$BACKUP" "$RESTORED"
# Для запуска без сети нужны локальные данные карт.
mkdir "$RESTORED/cache"
cp "$PROFILE"/cache/*.json.gz "$RESTORED/cache/"
HEARTHPULSE_DATA="$RESTORED" HEARTHPULSE_ISOLATED=1 "$APP" --smoke-test
```

Утилита копирует settings.json, историю через SQLite backup и локальные папки replays и library. Если в исходном профиле ещё нет файлов карт, сначала подготовьте кэш на тестовом профиле. Кэш, журналы, отдельные документы и прочие файлы она не переносит. Сохраните исходные данные до проверки результата. Не включайте копии в Git и диагностические архивы.

## English quick start

Keep the [stable installation](https://github.com/Manacost-Labs/Hearthpulse-Companion/releases/latest) and its data. Close the tracker from the tray, back up your profile and separately save the replay library in Documents. Unpack a trusted Portable build in a new directory. Check the detected game folder, log permissions, language, panel placement and scale. Restart Hearthstone if logging changed.

Settings → About checks Stable first. Beta and Nightly add notifications for public previews of the selected channel. Download a preview manually into a separate directory. For a closed test, use only the build provided by the team. To roll back, close Portable and reopen the original installation. Changing the channel alone does not downgrade the app.

Record the build, OS, mode, turn and expected and actual results. Inspect the local diagnostics archive before sharing. Leave game logs out unless necessary. Never share a profile backup.

For an offline recovery rehearsal, use the commands above with an existing profile, two new private directories and the executable path. The helper copies settings, SQLite history and local replay folders. The offline smoke test also needs cached card data. Keep the original until the restored history has been checked.
