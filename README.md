# Chess Arena

Игровой API-сервер для шахмат по сети. Сервер хранит партии и знает правила, а играть можно из любого клиента:
графического, консольного, браузера или своего собственного на любом языке. Все они играют друг с другом.

![Графический клиент](docs/desktop.png)

## Запуск

Нужен [.NET 10 SDK](https://dotnet.microsoft.com/download). Решение `ChessArena.slnx` открывается в Visual Studio 2026 и
VS Code.

```sh
dotnet run --project src/Chess.Server     # сервер и веб-клиент: http://localhost:5080
dotnet run --project src/Chess.Desktop    # графический клиент
dotnet run --project src/Chess.Cli -- play --color white --time 5+3    # консольный клиент
```

Создайте партию в одном клиенте и войдите в неё по коду из другого. Нет соперника — выберите бота в графическом клиенте
или запустите его отдельно: `dotnet run --project src/Chess.Cli -- bot --level 2`.

Чтобы играть с другого компьютера в той же сети, откройте сервер наружу и укажите клиентам его адрес:

```sh
dotnet run --project src/Chess.Server -- --urls http://0.0.0.0:5080
dotnet run --project src/Chess.Cli -- list --server http://192.168.1.10:5080
```

## Клиенты

| Клиент | Возможности |
|---|---|
| Графический, `src/Chess.Desktop` | мышь и перетаскивание, просмотр ходов, бот, PGN и FEN, темы и цвета доски |
| Консольный, `src/Chess.Cli` | игра и просмотр в терминале, отдельные команды для скриптов, бот |
| Веб, `src/Chess.Server/wwwroot` | игра в браузере, в том числе с телефона; чистый JS без библиотек |
| Пример на Python, `demo/mini_client.py` | бот в 50 строк: с него удобно начать свой клиент |

Во всех клиентах F1 открывает справку. Параметры командной строки:

```
Chess.Desktop [файл.pgn] [--join КОД] [--server АДРЕС] [--name ИМЯ]
chess play | join | watch | list | create | show | move | resign | pgn | bot | config
```

Подробности о командах консольного клиента — `dotnet run --project src/Chess.Cli -- --help`.

## Свой клиент

Хватит HTTP и JSON, правила шахмат знать не нужно: сервер присылает список возможных ходов. Всё описано в
[docs/protocol.md](docs/protocol.md). Для C# есть готовый SDK `src/Chess.Sdk`. Он необязателен, но код с ним короче. Вот бот
целиком: сохраните его в корне репозитория как `bot.cs` и запустите командой `dotnet run bot.cs`.

```csharp
#:project src/Chess.Sdk
#:property PublishAot=false
using Chess.Core;
using Chess.Protocol;
using Chess.Sdk;

var session = await new ChessHttpClient("http://localhost:5080").RegisterAsync("Анна");
IChessClient client = new ChessHttpClient("http://localhost:5080", session.Token);

var seat = await client.CreateGameAsync(new CreateGameRequest(PieceColor.White));
Console.WriteLine($"Код партии: {seat.Game.Id}");
await foreach (var game in client.WatchGameAsync(seat.Game.Id))
{
    if (game.Status == GameStatus.Active && game.Turn == seat.Color)
    {
        await client.MoveAsync(game.Id, new MoveRequest(game.LegalMoves[0], game.Version));
    }
}
```

## Демонстрация и тесты

- [docs/walkthrough.ipynb](docs/walkthrough.ipynb) — рассказ о проекте: партия окна с терминалом, перезапуск сервера и путь
  одного хода в коде. Запуск: `uvx --from jupyterlab jupyter-lab docs/walkthrough.ipynb`.
- [demo/chess-arena.ipynb](demo/chess-arena.ipynb) — запуск сервера, партия через командную строку, боты и свой клиент.
  Открывается в VS Code или так: `uvx --from jupyterlab jupyter-lab demo/chess-arena.ipynb`.
- [demo/opera-game.pgn](demo/opera-game.pgn) — запись партии, чтобы открыть её в графическом клиенте.
- `dotnet test` — правила, сервер и графический клиент.

## Где что лежит

| Папка | Содержимое |
|---|---|
| `src/Chess.Core` | партия, часы и боты; правила шахмат считает библиотека [Gera.Chess](https://github.com/Geras1mleo/Chess) (MIT) |
| `src/Chess.Sdk` | необязательный SDK для клиентов на C#; на нём сделаны графический и консольный клиенты |
| `src/Chess.Server` | сервер и форматы его сообщений (`Messages.cs`); партии хранит в `src/Chess.Server/data` |
| `docs/design.md` | устройство проекта и принятые решения |

Настройки клиентов лежат в папке `ChessArena` внутри папки настроек пользователя: `%APPDATA%` в Windows,
`~/Library/Application Support` в macOS, `~/.config` в Linux. Другую папку задаёт переменная `CHESS_ARENA_HOME`.
