# Скрипты для ПК разработки

Лежат в `C:\Users\vladi\` на ПК, запускаются с Mac по SSH: `ssh vladi@<ПК> 'powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\vladi\<скрипт>.ps1'`.
Всё, что должно работать на рабочем столе пользователя (окна, клавиатура, звук), запускается через задачу планировщика в его сеансе — из сеанса SSH это не видно и не слышно.

| Скрипт | Что делает |
|---|---|
| `run.ps1 <аргументы dotnet>` | `dotnet …` в папке проекта, например `test tests/Parley.Tests` |
| `deploy.ps1` | остановить Parley, собрать, запустить на рабочем столе; для разработки выключает скрытие субтитров из скриншотов |
| `toggle.ps1` | нажать Ctrl+Alt+T на рабочем столе |
| `play.ps1 -Files en30,ru5 [-Device MAG]` | проиграть файлы из `Work\audio` на рабочем столе |
| `shot.ps1` | скриншот рабочего стола в `Work\shot.png` |
| `insession.ps1 -Name x -Command "…" [-NoWait]` | любая команда в сеансе пользователя, вывод в `Work\insession-x.log` |
| `spike.ps1 <команда>` | прототип этапа 0 из сеанса SSH |
| `setproxy.ps1` | прописать прокси перевода `http://<Mac>:8899` и перезапустить Parley |

`../dev-proxy.py` на Mac — прокси только до openrouter.ai:443, если на ПК OpenRouter без VPN недоступен.
