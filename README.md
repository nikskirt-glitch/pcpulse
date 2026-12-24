# PC Pulse 1.0.1
Мониторинг производительности ПК во время игр. Windows 10/11 x64, C# / .NET 8 / WPF, без сторонних библиотек.

## Установка
Запусти PCPulse-Setup.exe (без прав администратора) или просто PCPulse.exe.
Данные: %LOCALAPPDATA%\PCPulse (settings, history, games, usage, pcpulse.log).

## Сборка на Windows
Нужен .NET 8 SDK:  `dotnet publish -c Release --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish`
Установщик (NSIS): `makensis -INPUTCHARSET UTF8 tools\installer.nsi`

## Структура
Core — модели, хранение, запись сессий, анализ и фразы, итоги, требования игр, правила определения игр.
Win — датчики, процессы, поиск игр, фоновый движок. UI — интерфейс.
tools/phrases.py — база фраз (генерирует Core/Phrases.cs). Tests — проверки логики (`dotnet run`).

## Ограничения
- Температура CPU: только при запущенном LibreHardwareMonitor с Remote Web Server (порт 8085).
- FPS не измеряется.
- Оценка «Подходит ли мой ПК?» по названию видеокарты приблизительная; требования в Core/Requirements.cs (проверено 2026-12-23).
- Размытие за окном работает только в Windows 11 22H2+; в Windows 10 стекло без него.
- Значок самого EXE всегда новогодний; в фиолетовом стиле меняются значки окна, трея и ярлыков.
- Мини-режим может не показываться поверх эксклюзивного полноэкранного режима.
- Чат — намеренно неактивное поле (бета).

## Сборка на GitHub
После каждой отправки кода GitHub Actions сам прогоняет тесты и собирает EXE и установщик.
Вкладка Actions → последний запуск → Artifacts → PCPulse.

Шрифт: PulseSans — статичные начертания из Google Sans (SIL Open Font License 1.1, Copyright 2025 The Google Sans Project Authors).
