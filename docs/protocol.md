# Протокол Chess Arena

Обычный HTTP и JSON. Этого документа хватает, чтобы написать свой клиент на любом языке. Правила шахмат знать
не нужно: сервер сам присылает список возможных ходов.

Готовый пример в 50 строк — [mini_client.py](../demo/mini_client.py). Машинное описание (OpenAPI) сервер отдаёт по
адресу `/openapi/v1.json`.

## Как сыграть партию

1. Получить токен: `POST /api/v1/players`.
2. Создать партию (`POST /api/v1/games`) или войти в чужую по коду (`POST /api/v1/games/{id}/join`).
   В ответе — ваш цвет.
3. Открыть поток `GET /api/v1/games/{id}/events`. Первое событие приходит сразу, следующие — при каждом изменении.
4. Если `status` равен `active`, а `turn` — вашему цвету, выбрать ход из `legalMoves` и отправить его вместе с `version`.
5. Закончить, когда `status` станет `finished`. Сервер сам закроет поток.

```sh
S=http://localhost:5080/api/v1

curl $S/players -H 'Content-Type: application/json' -d '{"name": "Анна"}'
# {"name":"Анна","token":"4a7db349…"}

curl $S/games -H 'Authorization: Bearer 4a7db349…' -H 'Content-Type: application/json' \
     -d '{"color": "white", "timeControl": "5+3"}'
# {"color":"white","game":{"id":"K7QX","status":"waiting","version":0,…}}

curl -N $S/games/K7QX/events
# data: {"id":"K7QX","status":"active","version":1,…}

curl $S/games/K7QX/moves -H 'Authorization: Bearer 4a7db349…' -H 'Content-Type: application/json' \
     -d '{"move": "e2e4", "version": 1}'
```

## Запросы

Все пути начинаются с `/api/v1`. Токен передаётся в заголовке `Authorization: Bearer <токен>`. Смотреть партии можно
без него.

| Запрос | Токен | Тело | Ответ |
|---|---|---|---|
| `POST /players` | | `{"name"}`, до 20 символов | `{"name", "token"}` |
| `GET /players/me` | да | | `{"name"}`; 401, если токен не подходит |
| `GET /games?status=waiting` | | | список состояний, новые первыми; `status` необязателен |
| `POST /games` | да | `{"color", "timeControl", "fen"}`, всё необязательно | место за доской |
| `POST /games/{id}/join` | да | | место за доской |
| `GET /games/{id}` | | | состояние |
| `GET /games/{id}/events` | | | поток состояний |
| `POST /games/{id}/moves` | да | `{"move", "version"}` | состояние |
| `POST /games/{id}/resign` | да | | состояние |
| `POST /games/{id}/draw` | да | | состояние |
| `GET /games/{id}/pgn` | | | запись партии, текст PGN |

- **Место за доской** — `{"color": "white", "game": {…состояние…}}`.
- **`color`**: `white` или `black`; если не указан, цвет выбирается случайно.
- **`timeControl`**: `минуты+секунды за ход`, например `5+3`; если не указан, партия идёт без часов.
- **`move`**: `e2e4`, превращение — `e7e8q`. Стандартная запись (`Nf3`, `O-O`) тоже подходит.
- **`join`** можно повторять: игрок вернётся на своё место. Так клиент переподключается после перезапуска.
- **`resign`** в партии, куда ещё никто не вошёл, отменяет её.
- **`draw`** предлагает ничью, а если её уже предложил соперник — принимает. Ход соперника отклоняет предложение.

## Состояние партии

```json
{
  "id": "K7QX",
  "status": "active",
  "version": 2,
  "white": "Анна",
  "black": "Борис",
  "turn": "black",
  "startFen": "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",
  "fen": "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1",
  "moves": ["e4"],
  "lastMove": "e2e4",
  "legalMoves": ["a7a6", "a7a5", "b7b6", "…"],
  "drawOfferedBy": null,
  "timeControl": "5+3",
  "clock": { "whiteMs": 302993, "blackMs": 299999 },
  "result": null
}
```

| Поле | Значение |
|---|---|
| `status` | `waiting` — ждёт соперника, `active` — идёт, `finished` — закончена |
| `version` | растёт при каждом изменении партии |
| `white`, `black` | имена; `null` — место свободно |
| `moves` | все ходы в стандартной записи |
| `legalMoves` | возможные сейчас ходы; пусто, если партия не идёт |
| `drawOfferedBy` | кто предложил ничью и ждёт ответа |
| `clock` | сколько времени осталось на момент отправки; между событиями клиент отсчитывает его сам |
| `result` | `{"winner": "white", "reason": "checkmate"}`; при ничьей `winner` — `null` |

`reason`: `checkmate`, `resignation`, `timeout`, `stalemate`, `insufficientMaterial`, `threefoldRepetition`,
`fiftyMoves`, `agreement`, `aborted` (партию отменили до прихода соперника).

## События

Поток — стандартный [Server-Sent Events](https://developer.mozilla.org/docs/Web/API/Server-sent_events): строки
`data: {…}`, в каждой — **полное** состояние. Если клиент не успевает читать, промежуточные состояния пропускаются,
но последнее он получит всегда. После обрыва связи достаточно открыть поток снова.

## Ошибки

Отказ приходит в формате Problem Details. Текст из `detail` можно показать игроку:

```json
{ "title": "Conflict", "status": 409, "detail": "Партия уже изменилась: версия 2, а в запросе 1." }
```

| Код | Когда |
|---|---|
| 400 | невозможный ход, неверный FEN, контроль времени или JSON |
| 401 | нет токена или он неизвестен серверу |
| 403 | вы не играете в этой партии |
| 404 | такой партии нет |
| 409 | сейчас ход соперника, он ещё не пришёл, партия закончена, места заняты или `version` устарела |

При 409 из-за `version` ход повторять не надо: новое состояние уже пришло или вот-вот придёт событием. Благодаря этому
один и тот же ход, отправленный дважды из-за плохой связи, не применится два раза.
