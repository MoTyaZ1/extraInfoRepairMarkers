# Extra Info Repair Markers

Показывает состояние повреждённых устройств на метках ремонта. Видимость меток и их оформление можно менять в игре.

[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3755568522) · Версия 1.1.6 · Barotrauma 1.15.41.0 · Клиентский мод

## Сборка для Windows

Понадобятся PowerShell 7 и локальная копия игры указанной версии. В корне репозитория укажи путь к папке с Barotrauma.dll и выполни команды.

~~~powershell
$game = 'C:\Steam\steamapps\common\Barotrauma'
.\Build.ps1 -GameDir $game -CheckOnly
.\Build.ps1 -GameDir $game
~~~

Первая команда сборки проверяет код в памяти. Вторая записывает библиотеки в **Extra Info Repair Markers/bin**. Скопируй папку **Extra Info Repair Markers** в **LocalMods** игры и включи мод. Если уже установлена версия из Workshop, отключи её перед проверкой локальной копии.

## Исходники

В папке **Extra Info Repair Markers** находятся исходники C#, манифесты и переводы. Общий код из **Shared** включён в сборку. Для проверки с библиотеками Linux и macOS передай пути к соответствующим установкам игры через -LinuxGameDir и -MacGameDir. Без этих параметров скрипт меняет ссылку на MonoGame в сборке Windows.

Условия использования приведены в [LICENSE.txt](Extra%20Info%20Repair%20Markers/LICENSE.txt).