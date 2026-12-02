# Chess Game

Online chess you can play with a friend in the browser. One person creates a game, sends the link, and you play in real time.

I started this as a console app to practice OOP in C#, then a WPF board, and eventually turned it into a proper online game with ASP.NET Core, SignalR and Blazor WebAssembly.

![Game screenshot](docs/screenshot.jpg)

## What it can do

- Real-time games over SignalR: create a room, share the link or the 6-character code, play
- All chess rules: castling, en passant, promotion, check, checkmate, stalemate
- Automatic draws: threefold repetition, the 50-move rule, insufficient material
- Time controls (1+0, 3+2, 5+0, 10+0, 15+10, 30+0, or no clock) with increment
- Resign, offer/accept a draw, rematch (colors swap)
- If you refresh the page or lose connection you get back into your game. If you're gone for more than 60 seconds, you lose
- Spectators: if a game is full, the link opens it in watch mode
- List of open games on the home page
- Click-to-move or drag & drop, legal move hints, last move highlight
- Works on mobile, light and dark theme

## How it works

The server is the only source of truth. The browser can show legal moves instantly because it runs the same rules library, but every move is checked again on the server before it counts. Clocks are also measured on the server, so a slow or modified client can't cheat time.

```
ChessGame.Logic         domain: board, pieces, rules, FEN/SAN. No dependencies
ChessGame.Contracts     messages shared by server and client (DTOs, enums, hub interface)
ChessGame.Server        ASP.NET Core host: game rooms, clocks, thin SignalR hub
ChessGame.Web           Blazor WebAssembly client
ChessGame.Logic.Tests   rules tests, including perft
ChessGame.Server.Tests  game room tests: turns, clocks, timeouts, draws, rematch
```

Dependencies only point inwards: `Server` and `Web` know about `Logic` and `Contracts`, but `Logic` knows nothing about the web, SignalR or the UI language.

A few details I care about:

- **Move generation is tested with perft.** Perft counts every possible position a few moves deep and compares it to known numbers. If castling, en passant or pins are even slightly wrong, the count is off. The engine matches the reference numbers for the standard test positions (e.g. 197,281 positions at depth 4 from the start).
- **Each piece is its own class** (`Pawn`, `Knight`, `King`...) that knows how it moves. `GameState` handles king safety and game end; FEN and SAN have their own classes.
- **The hub is just an adapter.** It validates input, calls `GameRoom` and broadcasts the result. All game rules (turns, clocks, draws, rematch) live in `GameRoom`, which takes the current time as a parameter, so it's easy to unit test.
- **Errors are codes, not text.** The engine and server return things like `MoveError.LeavesKingInCheck`; the client decides how to say it. The UI is in Armenian, but the backend doesn't care.
- **Rooms are thread-safe**, so two moves arriving at the same moment can't break a game. A background service checks clocks, handles abandoned games and removes old rooms.
- **Players are identified by a random token** stored in the browser tab, not by the connection. That's how reconnecting puts you back in your seat.

## Running it locally

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/Levon229/ChessGame.git
cd ChessGame
dotnet run --project ChessGame.Server --launch-profile http
```

Open http://localhost:5207, create a game, then open the link in a second tab (or send it to someone on your network) to play the other side.

Run the tests:

```bash
dotnet test
```

## Tech

C# / .NET 10, ASP.NET Core, SignalR, Blazor WebAssembly, xUnit. No database: games live in memory, so restarting the server ends them.

## Ideas for later

- Accounts and ratings
- Saving finished games and exporting PGN
- Premoves and sounds
- A simple bot to play against

---

Made by [Levon Manukyan](https://github.com/Levon229)
