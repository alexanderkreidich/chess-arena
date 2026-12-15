using Chess.Core;
using Chess.Protocol;
using Chess.Server;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options => ChessJson.Configure(options.SerializerOptions));
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "Chess Arena";
    document.Info.Description = "Токен из POST /players передаётся в заголовке «Authorization: Bearer …». "
        + "Он нужен, чтобы создавать партии и играть; смотреть можно без него.";
    return Task.CompletedTask;
}));

// Чужому веб-клиенту можно обращаться с любого адреса: токен передаётся заголовком, а не cookie.
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PlayerStore>();
builder.Services.AddSingleton<GameStore>();

var app = builder.Build();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    ExceptionHandler = context => ApiException.ToResponse(context).ExecuteAsync(context),

    // Отказ игроку — обычная работа, а не сбой: в журнал ошибок его не пишем.
    SuppressDiagnosticsCallback = context => context.Exception is ApiException or ChessException or BadHttpRequestException,
});
app.UseStatusCodePages();
app.UseFileServer();
app.UseCors();
app.MapOpenApi();

var players = app.MapGroup("/api/v1/players").WithTags("Игроки");
players.MapPost("/", (CreatePlayerRequest request, PlayerStore store) => store.Register(request.Name))
    .WithSummary("Получить токен игрока");
players.MapGet("/me", (Player player) => new { player.Name })
    .WithSummary("Проверить токен");

var games = app.MapGroup("/api/v1/games").WithTags("Партии");
games.MapGet("/", (string? status, GameStore store) => store.List(ParseStatus(status)))
    .WithSummary("Список партий, новые первыми; status: waiting, active или finished");
games.MapPost("/", (CreateGameRequest request, Player player, GameStore store) => store.Create(player, request))
    .WithSummary("Создать партию и сесть за доску");
games.MapPost("/{id}/join", (string id, Player player, GameStore store) => store.Get(id).Join(player))
    .WithSummary("Войти в партию или вернуться на своё место");
games.MapGet("/{id}", (string id, GameStore store) => store.Get(id).GetState())
    .WithSummary("Текущее состояние партии");
games.MapGet("/{id}/events", (string id, GameStore store, IHostApplicationLifetime lifetime, HttpContext context) =>
    {
        var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
        context.Response.RegisterForDispose(stop);
        return TypedResults.ServerSentEvents(store.Get(id).Watch(stop.Token));
    })
    .WithSummary("Поток состояний партии (Server-Sent Events)");
games.MapPost("/{id}/moves", (string id, MoveRequest request, Player player, GameStore store) =>
        store.Get(id).Move(player, request))
    .WithSummary("Сделать ход");
games.MapPost("/{id}/resign", (string id, Player player, GameStore store) => store.Resign(id, player))
    .WithSummary("Сдаться или отменить партию, в которую никто не вошёл");
games.MapPost("/{id}/draw", (string id, Player player, GameStore store) => store.Get(id).OfferDraw(player))
    .WithSummary("Предложить ничью или принять предложение");
games.MapGet("/{id}/pgn", (string id, GameStore store) =>
        TypedResults.Text(store.Get(id).GetPgn(), "application/x-chess-pgn"))
    .WithSummary("Запись партии в PGN");

// Партии загружаем сразу, а не при первом запросе: часы должны пойти со стартом сервера.
app.Services.GetRequiredService<GameStore>();
app.Run();

// Встроенный разбор enum различает регистр, а в JSON статусы пишутся со строчной буквы.
static GameStatus? ParseStatus(string? text) =>
    text is null ? null
    : Enum.TryParse<GameStatus>(text, ignoreCase: true, out var status) ? status
    : throw new ApiException(StatusCodes.Status400BadRequest, "status: waiting, active или finished.");
