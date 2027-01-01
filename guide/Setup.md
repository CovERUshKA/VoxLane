# Connection checklist / Проверка соединения

[Quick start](../README.md) · [Инструкция](../README.ru.md)

| Symptom | Что проверить |
| --- | --- |
| The phone cannot connect / Телефон не видит ПК | Выберите IP домашнего адаптера на ПК. Гостевой Wi-Fi может изолировать клиентов. Для передачи звука используется TCP 46781. Смените код кнопкой обновления и повторите подключение. |
| The camera opens a download / Камера скачивает файл | Обычная камера нужна для временной ссылки на APK. Вернитесь к подключению и сканируйте другой код внутри VoxLane. |
| Voice meter moves but the game is silent / Игра не слышит голос | Проверьте, что в игре выбран тот же вход, что и в «Микрофон в игре». Включите эффекты Windows для устройства. Откройте проверку голоса в игре. Некоторые игры держат вход закрытым до начала звонка. |
| APO unavailable / Эффект недоступен | Убедитесь, что устройство записи активно, а слот обработки свободен. При наличии чужого эффекта выберите другой вход. Старый модуль MixDeck можно обновить через сам MixDeck. |
| MixDeck cannot share / Не работает общий вход | Закройте старые запущенные копии. Нужны MixDeck 1.3+, модуль v2 и одна сессия Windows с одинаковым уровнем прав. Если приложение запущено от администратора, закройте его и откройте обычным способом. |
| Echo or feedback / Эхо | Подключите наушники, проверьте, что игра не выводит звук в CABLE Input. Для передачи звука отдельного приложения через кабель направьте туда только это приложение. Не используйте тот же кабель как источник обратного звука. |
| No stereo / Нет стерео | На телефоне переключите источник на «Телефон», выберите наушники как мультимедийный выход Android. Включите «Звук Windows» до подключения, затем на ПК после соединения. |
| Audio stops with the screen locked / Связь обрывается при блокировке | Запустите сеанс при открытом приложении, разрешите уведомление о передаче. На Samsung проверьте, не перевела ли система VoxLane в глубокий сон. |
| Audio breaks up / Прерывания | Попробуйте сеть 5 ГГц с хорошим сигналом и увеличьте буфер. Отключите обратный звук для проверки канала микрофона. |

## English

Use a private network that allows devices to talk to each other on TCP 46781. Select the PC's LAN address. The optional temporary APK page and the in-app pairing code are different. If the game is silent, open its microphone test and check that the selected input matches VoxLane, device effects are enabled and the driver allows capture processing. For shared audio, quit older instances and open both apps as the same user. If audio drops, increase the buffer. For stereo, select the phone microphone, connect headphones and enable return audio on the phone before pairing and on the PC afterwards.

## Removal / Удаление

If you enabled startup or quick connection, turn off startup and revoke the trusted code in Windows Settings inside VoxLane. Forget the PC on Android. Use **Exit** from the tray menu before removing the Windows app.

Если включали автозапуск или быстрое подключение, отключите автозапуск и отзовите доступ в настройках VoxLane на ПК. На телефоне нажмите «Забыть ПК». Перед удалением приложения выберите «Выйти» в меню значка в трее.

Close the applications and any audio sessions. To remove the effect, use the app's microphone effect settings and confirm the audio restart. Keep the effect if another app still needs it. Uninstall MSI packages in Windows Settings or remove the portable executable. Android can be uninstalled separately.

Закройте приложения и звонки. Для удаления общего эффекта откройте «Настройки APO» и подтвердите перезапуск звука. Если эффект нужен второй программе, оставьте его. Программы, установленные через MSI, удаляются в параметрах Windows. Переносимый EXE и Android-приложение удаляются отдельно.
