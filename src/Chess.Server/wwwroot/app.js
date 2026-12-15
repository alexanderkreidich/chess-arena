// Веб-клиент Chess Arena. Правил шахмат здесь нет: сервер присылает позицию и список возможных ходов.

const API = '/api/v1';
const $ = (id) => document.getElementById(id);
const PIECES = { k: 'king', q: 'queen', r: 'rook', b: 'bishop', n: 'knight', p: 'pawn' };
const COLORS = { white: 'белые', black: 'чёрные' };
const REASONS = {
  checkmate: 'мат',
  resignation: 'соперник сдался',
  timeout: 'время вышло',
  stalemate: 'пат',
  insufficientMaterial: 'мат невозможен',
  threefoldRepetition: 'троекратное повторение',
  fiftyMoves: 'правило 50 ходов',
  agreement: 'по соглашению',
  aborted: 'партия отменена',
};

let game = null; // последнее состояние с сервера
let myColor = null; // null — зритель
let receivedAt = 0; // когда пришло состояние: от этого момента считаем часы
let selected = null; // выбранное поле
let flipped = false;
let events = null; // поток состояний открытой партии

// ---------- Сервер ----------

async function api(path, { method = 'GET', body } = {}) {
  let response;
  try {
    response = await fetch(API + path, {
      method,
      headers: {
        'Content-Type': 'application/json',
        ...(localStorage.token && { Authorization: `Bearer ${localStorage.token}` }),
      },
      body: body && JSON.stringify(body),
    });
  } catch {
    throw new Error('Сервер недоступен.');
  }
  const data = await response.json();
  if (!response.ok) throw Object.assign(new Error(data.detail ?? data.title), { status: response.status });
  return data;
}

/** Регистрирует игрока, если он новый, сменил имя или сервер его забыл. */
async function signIn() {
  const name = $('name').value.trim();
  if (localStorage.token && localStorage.name === name) {
    try {
      await api('/players/me');
      return;
    } catch (error) {
      if (error.status !== 401) throw error;
    }
  }
  localStorage.removeItem('token');
  const player = await api('/players', { method: 'POST', body: { name } });
  localStorage.token = player.token;
  localStorage.name = player.name;
}

/** Выполняет действие и показывает ошибку, если она случилась. */
async function attempt(action) {
  try {
    notify('');
    await action();
  } catch (error) {
    notify(error.message);
  }
}

function notify(text) {
  $('notice').textContent = text;
}

// ---------- Вход в партию ----------

function enter(id) {
  if (location.hash === `#${id}`) openGame(id);
  else location.hash = id; // откроет обработчик hashchange
}

/** Садится за доску; если места заняты — смотрит. Так же возвращаемся в свою партию после перезагрузки. */
async function openGame(id) {
  await attempt(async () => {
    closeGame();
    let seat;
    try {
      seat = await api(`/games/${id}/join`, { method: 'POST' });
    } catch (error) {
      if (error.status !== 409) throw error;
      seat = { color: null, game: await api(`/games/${id}`) };
    }
    myColor = seat.color;
    flipped = myColor === 'black';
    $('lobby').hidden = true;
    $('game').hidden = false;
    show(seat.game);
    watch(seat.game.id);
  });
  if (!game) showLobby(id);
}

function watch(id) {
  events = new EventSource(`${API}/games/${id}/events`);
  events.onmessage = (message) => {
    notify('');
    show(JSON.parse(message.data));
    if (game.status === 'finished') events.close(); // иначе браузер подключится снова
  };
  events.onerror = () => notify('Нет связи, подключаюсь…');
}

function closeGame() {
  events?.close();
  events = game = myColor = selected = null;
}

function showLobby(code = '') {
  closeGame();
  $('lobby').hidden = false;
  $('game').hidden = true;
  $('code').value = code;
  document.title = 'Chess Arena';
  refreshGames();
}

async function refreshGames() {
  if ($('lobby').hidden) return;
  let games;
  try {
    games = (await api('/games')).filter((item) => item.status !== 'finished');
  } catch (error) {
    notify(error.message);
    return;
  }
  const rows = [
    ...games.map((item) => {
      const waiting = item.status === 'waiting';
      const who = element('span', { className: 'who' },
        waiting ? (item.white ?? item.black) : `${item.white} — ${item.black}`,
        element('small', {},
          element('span', { className: 'id' }, item.id), ` · ${item.timeControl ?? 'без часов'}`,
          waiting ? ` · вам ${item.white ? 'чёрные' : 'белые'}` : ` · ходов: ${item.moves.length}`));
      const button = element('button', { onclick: () => submitAndEnter(item.id) }, waiting ? 'Играть' : 'Открыть');
      return element('li', {}, who, button);
    }),
    ...(games.length ? [] : [element('li', { className: 'empty' }, 'Пока никого. Создайте партию или запустите бота.')]),
  ];
  // Без изменений не перерисовываем, чтобы не сбивать фокус с кнопок.
  if (rows.map((row) => row.textContent).join() !== [...$('games').children].map((row) => row.textContent).join()) {
    $('games').replaceChildren(...rows);
  }
}

function submitAndEnter(id) {
  if (!$('name').reportValidity()) return;
  attempt(async () => {
    await signIn();
    enter(id);
  });
}

// ---------- Доска ----------

function show(state) {
  if (game && state.version < game.version) return;
  game = state;
  receivedAt = performance.now();
  if (!isMyTurn()) selected = null;
  render();
}

const isMyTurn = () => game?.status === 'active' && game.turn === myColor;

/** Разбирает первую часть FEN: { e1: 'K', ... }. Заглавные — белые. */
function parseBoard(fen) {
  const board = {};
  fen.split(' ')[0].split('/').forEach((row, i) => {
    let file = 0;
    for (const symbol of row) {
      if (symbol >= '1' && symbol <= '8') file += Number(symbol);
      else board['abcdefgh'[file++] + (8 - i)] = symbol;
    }
  });
  return board;
}

function render() {
  renderBoard();
  renderPlayer($('top-player'), flipped ? 'white' : 'black');
  renderPlayer($('bottom-player'), flipped ? 'black' : 'white');
  renderMoves();
  $('status').textContent = statusText();
  document.title = isMyTurn() ? '● Ваш ход — Chess Arena' : `${game.id} — Chess Arena`;

  const playing = myColor && game.status === 'active';
  $('draw').hidden = !playing;
  $('draw').disabled = game.drawOfferedBy === myColor;
  $('draw').textContent = game.drawOfferedBy && game.drawOfferedBy !== myColor ? 'Принять ничью' : 'Ничья';
  $('resign').hidden = !myColor || game.status === 'finished';
  $('resign').textContent = game.status === 'waiting' ? 'Отменить' : 'Сдаться';
  $('pgn').href = `${API}/games/${game.id}/pgn`;
  $('pgn').download = `${game.id}.pgn`;
}

function renderBoard() {
  const board = parseBoard(game.fen);
  const targets = selected ? game.legalMoves.filter((move) => move.startsWith(selected)).map((move) => move.slice(2, 4)) : [];
  const inCheck = /[+#]$/.test(game.moves.at(-1) ?? '');
  const king = game.turn === 'white' ? 'K' : 'k';
  const files = flipped ? 'hgfedcba' : 'abcdefgh';
  const ranks = flipped ? '12345678' : '87654321';

  const focused = document.activeElement?.dataset.square;
  $('board').replaceChildren(...[...ranks].flatMap((rank, row) => [...files].map((file, column) => {
    const square = file + rank;
    const symbol = board[square];
    const cell = element('button', { className: 'square', disabled: !isMyTurn(), onclick: () => clickSquare(square) });
    cell.dataset.square = square;
    cell.setAttribute('aria-label', symbol ? `${square}, ${PIECES[symbol.toLowerCase()]}` : square);
    cell.classList.toggle('light', (row + column) % 2 === 0);
    cell.classList.toggle('last', [game.lastMove?.slice(0, 2), game.lastMove?.slice(2, 4)].includes(square));
    cell.classList.toggle('check', inCheck && symbol === king);
    cell.classList.toggle('selected', square === selected);
    cell.classList.toggle('target', targets.includes(square));
    cell.classList.toggle('taken', Boolean(symbol));
    if (column === 0) cell.append(element('i', { className: 'rank' }, rank));
    if (row === 7) cell.append(element('i', { className: 'file' }, file));
    if (symbol) cell.append(pieceImage(symbol));
    return cell;
  })));
  if (focused) $('board').querySelector(`[data-square=${focused}]`).focus();
}

function pieceImage(symbol) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  const use = document.createElementNS('http://www.w3.org/2000/svg', 'use');
  use.setAttribute('href', `pieces.svg#${PIECES[symbol.toLowerCase()]}`);
  svg.setAttribute('class', `piece ${symbol === symbol.toUpperCase() ? 'white' : 'black'}`);
  svg.append(use);
  return svg;
}

async function clickSquare(square) {
  const moves = selected ? game.legalMoves.filter((move) => move.startsWith(selected + square)) : [];
  if (moves.length === 0) {
    // Выбираем фигуру, которой можно пойти; повторное нажатие снимает выбор.
    const canMove = square !== selected && game.legalMoves.some((move) => move.startsWith(square));
    selected = canMove ? square : null;
    render();
    return;
  }
  const version = game.version;
  const move = moves.length > 1 ? await askPromotion(moves) : moves[0];
  selected = null;
  render();
  if (move) {
    await attempt(async () => show(await api(`/games/${game.id}/moves`, { method: 'POST', body: { move, version } })));
  }
}

/** Пешка дошла до края: ходы отличаются только последней буквой. */
function askPromotion(moves) {
  const dialog = $('promotion');
  return new Promise((resolve) => {
    dialog.replaceChildren(element('div', { className: 'row' }, ...moves.map((move) => {
      const symbol = myColor === 'white' ? move[4].toUpperCase() : move[4];
      const button = element('button', { onclick: () => dialog.close(move) }, pieceImage(symbol));
      button.setAttribute('aria-label', PIECES[move[4]]);
      return button;
    })));
    dialog.returnValue = '';
    dialog.addEventListener('close', () => resolve(dialog.returnValue), { once: true });
    dialog.showModal();
  });
}

// ---------- Панель ----------

function statusText() {
  if (game.status === 'waiting') return `Ждём соперника. Код партии: ${game.id}`;
  if (game.status === 'finished') {
    const { winner, reason } = game.result;
    if (reason === 'aborted') return 'Партия отменена';
    return `${winner ? `Победили ${COLORS[winner]}` : 'Ничья'}: ${REASONS[reason] ?? reason}`;
  }
  if (game.drawOfferedBy && myColor && game.drawOfferedBy !== myColor) return 'Соперник предлагает ничью';
  if (isMyTurn()) return 'Ваш ход';
  return `Ходят ${COLORS[game.turn]}`;
}

function renderPlayer(panel, color) {
  panel.classList.toggle('turn', game.status === 'active' && game.turn === color);
  panel.replaceChildren(
    element('span', { className: 'name' }, `${game[color] ?? 'место свободно'}${color === myColor ? ' (вы)' : ''}`),
    ...(game.clock ? [clockElement(color)] : []),
  );
}

function clockElement(color) {
  const running = game.status === 'active' && game.turn === color;
  const left = Math.max(0, game.clock[`${color}Ms`] - (running ? performance.now() - receivedAt : 0));
  const seconds = Math.ceil(left / 1000);
  const text = `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
  return element('span', { className: `clock${seconds < 20 ? ' low' : ''}` }, text);
}

function renderMoves() {
  const [, turn, , , , number] = game.startFen.split(' ');
  // Если партия началась с хода чёрных, первая ячейка белых пустая.
  const cells = [...(turn === 'b' ? ['…'] : []), ...game.moves];
  $('moves').replaceChildren(...cells.flatMap((san, i) => [
    ...(i % 2 === 0 ? [element('li', { className: 'number' }, `${Number(number) + i / 2}.`)] : []),
    element('li', { className: i === cells.length - 1 ? 'current' : '' }, san),
  ]));
  $('moves').scrollTop = $('moves').scrollHeight;
}

function element(tag, properties, ...children) {
  const node = Object.assign(document.createElement(tag), properties);
  node.append(...children);
  return node;
}

// ---------- События страницы ----------

$('create').onsubmit = (event) => {
  event.preventDefault();
  attempt(async () => {
    await signIn();
    const seat = await api('/games', {
      method: 'POST',
      body: { color: $('color').value || null, timeControl: $('time').value || null },
    });
    enter(seat.game.id);
  });
};

$('join').onsubmit = (event) => {
  event.preventDefault();
  submitAndEnter($('code').value.trim().toUpperCase());
};

$('draw').onclick = () => attempt(async () => show(await api(`/games/${game.id}/draw`, { method: 'POST' })));

$('resign').onclick = () => {
  const waiting = game.status === 'waiting';
  if (!waiting && !confirm('Сдаться?')) return;
  attempt(async () => {
    const state = await api(`/games/${game.id}/resign`, { method: 'POST' });
    if (waiting) location.hash = '';
    else show(state);
  });
};

$('flip').onclick = flip;
$('help-button').onclick = () => $('help').showModal();

function flip() {
  flipped = !flipped;
  render();
}

addEventListener('keydown', (event) => {
  if (event.key === 'F1') {
    event.preventDefault();
    if (!$('help').open) $('help').showModal();
  } else if (game && !event.metaKey && !event.ctrlKey && event.code === 'KeyF') {
    flip();
  } else if (game && event.key === 'Escape' && selected) {
    selected = null;
    render();
  }
});

/** В адресе хранится код партии: ссылку можно отправить сопернику, а страницу — перезагрузить. */
function route() {
  const id = location.hash.slice(1);
  if (id && localStorage.token) openGame(id);
  else showLobby(id);
}

addEventListener('hashchange', route);
setInterval(() => {
  if (game?.clock && game.status === 'active') {
    renderPlayer($('top-player'), flipped ? 'white' : 'black');
    renderPlayer($('bottom-player'), flipped ? 'black' : 'white');
  }
}, 250);
setInterval(refreshGames, 3000);
$('name').value = localStorage.name ?? '';
route();
