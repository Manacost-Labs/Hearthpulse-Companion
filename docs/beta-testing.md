# Как проверить тестовую сборку Hearthpulse

[Стабильная версия для Windows, macOS и Linux](https://github.com/Manacost-Labs/Hearthpulse-Companion/releases/latest) остаётся доступной независимо от тестирования. Закрытую сборку выдаёт команда тестирования. Не устанавливайте её поверх основной.

1. Закройте трекер, включая значок в трее. Сохраните копию папки данных, которую можно открыть из настроек. Сохранённые повторы из «Документов» скопируйте отдельно. Никому не передавайте копию профиля.
2. Распакуйте архив **Portable** в новую папку. Для Mac подберите arm64 для Apple Silicon или x64 для Intel. Не переносите файл настроек с основной учётной записью для проверки первого запуска.
3. Выберите язык. Проверьте обнаружение игры и состояние журналов. После изменения логов перезапустите Hearthstone. Импорт старых матчей можно пропустить. Выберите панели и масштаб. Помощник драфта Арены по умолчанию выключен.
4. В «Настройки → О приложении» выберите Stable, Beta или Nightly и нажмите кнопку проверки обновлений. Stable проверяется первым. Beta и Nightly дополнительно показывают уведомление о соответствующем тестовом выпуске. Закрытые артефакты GitHub Actions в эту ленту не входят.
5. Если что-то пошло не так, запишите версию, ОС, режим, ход, ожидаемое и фактическое поведение. «Сообщить о проблеме» сохраняет локальный архив. Проверьте его перед передачей. Игровые логи добавляйте только при необходимости и с согласия владельца. Отправка обратной связи выполняется отдельно.
6. Для возврата закройте Portable и откройте исходную стабильную копию. Выбор Stable отключает уведомления о тестовых сборках. Само переключение не меняет установленную версию.

На macOS функции, зависящие от чтения памяти игры, недоступны. На Linux отдельные форматы пакетов обновляются вручную. Windows может показать SmartScreen. Пакеты Beta для macOS не проходят нотариализацию Apple. Сверяйте происхождение файла и контрольную сумму.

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

## Сверка реальных игр

Для одной версии приложения и одного патча игры соберите локальный JSONL. Берите только согласованные наблюдения за живой игрой. Повторы, старые логи и синтетические прогоны учитывайте отдельно. Каждой сессии и каждому матчу присвойте случайный идентификатор из 32 строчных шестнадцатеричных цифр. При переподключении сохраните идентификатор матча. Не используйте BattleTag, имена игроков или идентификаторы учётных записей.

### Запись во время проверки

Для каждого участника заведите свой файл вне репозитория. С ним работает один человек. Команды пишут только в указанный локальный файл, не читают профиль и логи и ничего не отправляют. Подставьте в переменные путь к файлу, полный SHA проверяемой сборки и номер патча Hearthstone. Не добавляйте имена в поля.

Перед каждым запуском приложения подтвердите согласие участника и начните сессию. После каждой игры проверьте результат вручную по списку из дорожной карты. Учитывайте и матчи с обнаруженными ошибками, сами дефекты записывайте отдельно.

```sh
python3 tools/dev/beta_cohort.py "$RECORDS" --sha "$CANDIDATE_SHA" --patch "$GAME_PATCH" --start --consent
python3 tools/dev/beta_cohort.py "$RECORDS" --sha "$CANDIDATE_SHA" --patch "$GAME_PATCH" --verified constructed
python3 tools/dev/beta_cohort.py "$RECORDS" --sha "$CANDIDATE_SHA" --patch "$GAME_PATCH" --verified bg
python3 tools/dev/beta_cohort.py "$RECORDS" --sha "$CANDIDATE_SHA" --patch "$GAME_PATCH" --finish clean
```

Выберите только сыгранный режим. При повторной сверке того же матча после переподключения добавьте к `--verified` с указанием режима параметр `--reconnect "$MATCH_ID"`, где `MATCH_ID` взят из поля `match` первой записи. Если приложение упало, укажите `--finish crashed` до следующего запуска, даже если ни один матч не начался. При неизвестном исходе оставьте сессию открытой. Подсчёт остановится до выяснения результата. Для сводки объедините файлы одного кандидата и патча построчно, сохранив и начала сессий, и исходы. Исходные файлы оставьте у проверяющих.

### Совместимость с ручными записями

Пример структуры на вымышленных значениях, которые нельзя включать в итоговую выборку.

```jsonl
{"sha":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","patch":"example","live":true,"consent":true,"session":"11111111111111111111111111111111","crashed":false}
{"sha":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","patch":"example","live":true,"consent":true,"session":"11111111111111111111111111111111","match":"22222222222222222222222222222222","mode":"bg","verified":true}
```

Сохраните исход каждой сессии, в том числе без игры и с аварийным завершением. Для каждой игры отметьте режим `constructed` или `bg`. Поле `verified` означает, что матч проверен, независимо от обнаруженных ошибок. Не исключайте неудачные матчи. Ошибки и результаты сверки храните отдельно. Не передавайте сырые данные в GitHub.

```sh
python3 tools/dev/beta_cohort.py "$RECORDS" --sha "$CANDIDATE_SHA" --patch "$GAME_PATCH"
python3 tools/dev/beta_readiness.py "$REPORT"
```

В отчёт перенесите четыре счётчика вывода первой команды. Проверьте число повторов и сверяйте версию с проверенной сборкой. Сценарий отклоняет записи с лишними полями, другим патчем, противоречивым исходом или без подтверждения согласия. Полученные числа не подтверждают точность подсказок. Оцените точность отдельно по [плану](../BETA_ROADMAP.md).

## Бета без платных сертификатов

Приложение Windows поставляется без Authenticode. На Mac используется только локальная подпись ad-hoc, необходимая Apple Silicon. Она не подтверждает издателя. Нотариализация Apple не выполняется. Предупреждения описаны в [примечаниях к бете](../installer/BETA_NOTES.md).

Проверьте на чистых системах файлы, загруженные через браузер. Зафиксируйте предупреждения и случаи блокировки, не отключая защиту. Отметьте `unsigned_install_notice` после проверки предупреждений на странице загрузки и в описании релиза. Для `update_integrity` подтвердите проверку подписи списка SHA256SUMS.txt и latest.json встроенным ключом, отказ при изменённом файле и успешное обновление. Подпись обновлений Ed25519 остаётся обязательной и не требует платного сертификата.

Пробная сборка без публикации с отдельным номером версии выполняется командой

```sh
gh workflow run release.yml --ref main -f version="$VERSION" -f channel=Beta -f publish=false -f sign_selftest=false
```
