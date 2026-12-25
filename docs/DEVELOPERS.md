# Для разработчиков

NeoRing и NeoRingLink написаны на C# и собираются компилятором, который уже есть в Windows. Приложение для телефона написано на Java и собирается без Gradle, нужен Android SDK:

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
powershell -ExecutionPolicy Bypass -File phone\windows\build.ps1
powershell -ExecutionPolicy Bypass -File phone\android\build.ps1
```

Собрать можно и на Linux или в облачном агенте, порядок описан в [AGENTS.md](../AGENTS.md).

## Что где лежит

- `src/NeoRing.cs`: Кольцо, перехват мыши, действия, настройки
- `src/Neo.cs`: Общий неоновый вид окон
- `src/Life.cs`: Заметки и ИИ
- `src/Browser.cs`: Рабочие области
- `src/Chat.cs`: Чаты и тексты внутри областей
- `src/Guide.cs`: «Что делать дальше»
- `src/Memory.cs`: Память
- `src/Voice.cs`: Голосовые команды
- `src/Server.cs`: Сервер
- `src/Code.cs`: «Изменить NeoRing»
- `src/Grok.cs`: Работа с Grok
- `src/Web.cs`: Браузер внутри NeoRing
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
- `src/Areas.cs`: Связи и материалы рабочих областей
- `src/Machines.cs`: Список серверов и их сервисов
- `src/Money.cs`: Сбережения, доходы и расходы
- `src/Do.cs`: «Выполнить действия»
- `src/Hue.cs`: Цветовая гамма
- `src/lib`: Библиотеки Microsoft WebView2 и [их лицензия](../src/lib/WebView2-LICENSE.txt)
- `phone/android`: Приложение для телефона
- `phone/windows/NeoRingLink.cs`: Связь с телефоном, приём записей
- `phone/windows/Remote.cs`: Пульт: мышь, клавиатура, геймпад
- `phone/windows/Memory.cs`: Общая память
- `phone/windows/Spaces.cs`, `Rooms.cs`: Рабочие области, их чаты, тексты и файлы
- `phone/windows/Grok.cs`: Сессии Grok Build для телефона
- `phone/windows/Vds.cs`: Вход на сервер и команды
- `phone/windows/Tunnel.cs`: Связь через интернет
- `phone/windows/Camera.cs`, `Webcam.cs`: Камера телефона
- `phone/windows/Money.cs`: Доходы и расходы

Как устроены связь, память, деньги, пульт и Grok, описано в [логике работы](../phone/docs/LOGIC.md).
