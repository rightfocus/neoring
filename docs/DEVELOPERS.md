# Для разработчиков

NeoRing написан на C# и собирается компилятором, который уже есть в Windows. Приложение для телефона написано на Java и собирается без Gradle, нужен Android SDK:

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
powershell -ExecutionPolicy Bypass -File phone\android\build.ps1
```

Собрать можно и на Linux или в облачном агенте, порядок описан в [AGENTS.md](../AGENTS.md).

## Что где лежит

- `src/NeoRing.cs`: Кольцо, перехват мыши, действия, настройки
- `src/Neo.cs`: Общий неоновый вид окон
- `src/Life.cs`: Заметки и ИИ
- `src/Pins.cs`: Файлы и снимки в заметках
- `src/Phone.cs`: Просьбы с телефона: сессии ИИ, «Выполнить действия», сервер, шаблоны, напоминания, заметки и кнопки кольца
- `src/Browser.cs`: Рабочие области
- `src/Chat.cs`: Чаты и тексты внутри областей
- `src/Guide.cs`: «Что делать дальше»
- `src/Memory.cs`: Память
- `src/Memo.cs`: Подписи к записям памяти
- `src/Shells.cs`: окно «Консоль»: вкладки, список команд в `Commands.json`, отправка в чужие окна консолей
- `src/Term.cs`: консоль внутри NeoRing: запуск через ConPTY, разбор вывода и рисование экрана
- `src/Lock.cs`: Замок для иконок вокруг кольца, `RingLock.json`
- `src/Fit.cs`: Свободное место для новых окон и раскладка, когда места мало
- `src/Scale.cs`: масштаб окон через Ctrl и колёсико, выбранное лежит в `Scales.json`
- `src/Text.cs`: Текстовые документы, файлы в папке «Документы», закреплённые в `Texts.json`, обмен с телефоном `TextLink`
- `src/Record.cs`: запись экрана, области или звука. Файл пишет Media Foundation, пульт и рамка исключены из снимков
- `src/Tidy.cs`: «Оптимизировать окна» и время в кольце, `Layout.json` и `RingTime.json`
- `src/Load.cs`: Загрузка процессора под кольцом
- `src/LinkCursor.cs`: Второй курсор, которым управляет телефон
- `src/Mix.cs`: Сессии NeoRing, в которых отвечают разные ИИ. Данные в папке «Сессии NeoRing»
- `src/Pile.cs`: Пакет задач для такой сессии
- `src/Handoff.cs`: Передать задачи из таск трекера или промт со снимками экранов в существующую сессию ИИ, копии файлов в `Prompts`
- `src/Board.cs`: Таск трекер. Карточка из памяти хранит имя файла записи, данные в `Tasks.json`
- `src/Voice.cs`: Голосовые команды
- `src/Server.cs`: Сервер
- `src/Code.cs`: «Изменить NeoRing»
- `src/Grok.cs`: Работа с Grok
- `src/Web.cs`: Браузер внутри NeoRing
- `src/Film.cs`: Режим «Только видео»: скрипт для страницы, размер по ролику, кнопки поверх него
- `src/Surf.cs`: История, загрузки и настройки браузера, вопрос о уже открытой странице. Данные в `BrowserSettings.json` и `BrowserHistory.json`
- `src/SiteMarks.cs`: Закладки этого браузера
- `src/Camera.cs`: «Сделать фото» и «ВебКамера»
- `src/Templates.cs`: Шаблоны действий
- `src/Files.cs`: Действия с файлами
- `src/Remind.cs`: Напоминания
- `src/GrokBuild.cs`: Сессии Grok Build и окно сессий
- `src/ClaudeCode.cs`: Сессии Claude Code
- `src/Cursor.cs`: Сессии Cursor на компьютере
- `src/Cloud.cs`: Облачные сессии Cursor
- `src/Volume.cs`: Громкость и её ползунок
- `src/Tuner.cs`: Гитарный тюнер
- `src/Areas.cs`: Связи и материалы рабочих областей; новая область сразу заводит сессию NeoRing (`Area.Mix`)
- `src/Machines.cs`: Список серверов и их сервисов
- `src/Money.cs`: Сбережения, доходы и расходы
- `src/Do.cs`: «Выполнить действия»
- `src/Saver.cs`: «Информация про вашу жизнь»
- `src/Tokens.cs`: Сколько токенов Claude и Grok потрачено и осталось
- `src/MyIcons.cs`: Свои значки для кольца
- `src/Keys.cs`: Клавиши и кнопки мыши, которые открывают кольцо
- `src/Alerts.cs`: Уведомления с телефона. За сутки лежат в `Alerts.dat`, зашифрованы для учётной записи Windows
- `src/Studio.cs`: Окно студии
- `src/Sound.cs`: Звук студии: ASIO, запись, сведение
- `src/Beat.cs`, `Drums.cs`: Партия ударных и её сетка
- `src/Shelf.cs`: Папки с семплами, метки и память о том, в каких песнях семпл стоит
- `src/Pads.cs`: Драм-пады с телефона
- `src/Hush.cs`: Шумоподавление микрофона
- `src/Crypto.cs`: Окно криптовалют
- `src/Rates.cs`: График курса и метки
- `src/Markets.cs`: Binance и HTX, только чтение
- `src/Hue.cs`: Цветовая гамма
- `src/lib`: Библиотеки Microsoft WebView2 и [их лицензия](../src/lib/WebView2-LICENSE.txt)
- `phone/android`: Приложение для телефона
- `src/Link.cs`: Связь с телефоном: включение, код, окно «Телефон»
- `src/LinkServer.cs`: Приём записей и запросов телефона
- `src/LinkRemote.cs`: Пульт: мышь, клавиатура, геймпад
- `src/LinkMemory.cs`: Общая память
- `src/LinkSpaces.cs`, `LinkRooms.cs`: Рабочие области, их чаты, тексты и файлы
- `src/LinkGrok.cs`: Сессии Grok Build для телефона
- `src/LinkVds.cs`: Вход на сервер и команды
- `src/LinkTunnel.cs`: Связь через интернет
- `src/LinkCamera.cs`, `LinkWebcam.cs`: Камера телефона
- `src/LinkMoney.cs`: Доходы и расходы
- `src/LinkQr.cs`: QR-код для подключения
- `phone/windows`: Прежняя отдельная программа NeoRingLink. Она больше не нужна: всё, что она делала, теперь внутри NeoRing

Проверить связь без настоящего телефона: `NeoRing.exe --link-test <пустая папка> <код>`. Она слушает только этот компьютер, порт задаёт переменная `NEORING_TEST_PORT`.

Как устроены связь, память, деньги, пульт и Grok, описано в [логике работы](../phone/docs/LOGIC.md).
