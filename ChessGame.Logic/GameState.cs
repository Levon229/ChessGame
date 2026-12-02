using System.Text;
using ChessGame.Logic.Models;

namespace ChessGame.Logic;

[Flags]
public enum CastlingRights
{
    None = 0,
    WhiteKingside = 1,
    WhiteQueenside = 2,
    BlackKingside = 4,
    BlackQueenside = 8,
    All = 15
}

public enum GameStatus
{
    Ongoing,
    Checkmate,
    Stalemate,
    FiftyMoveRule,
    ThreefoldRepetition,
    InsufficientMaterial
}

public sealed record MoveResult(bool Success, string? Error = null, string? San = null, Move? Move = null)
{
    public static MoveResult Fail(string error) => new(false, error);
}

/// <summary>
/// Full chess position + history: all FIDE rules (castling, en passant, promotion,
/// checkmate, stalemate, 50-move rule, threefold repetition, insufficient material).
/// </summary>
public sealed class GameState
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private readonly List<string> _san = [];
    private readonly List<string> _uci = [];
    private readonly Dictionary<string, int> _repetitions = [];

    private GameState() { }

    public Board Board { get; private set; } = new();
    public bool WhiteToMove { get; private set; } = true;
    public CastlingRights Castling { get; private set; }
    public Coordinate? EnPassant { get; private set; }
    public int HalfmoveClock { get; private set; }
    public int FullmoveNumber { get; private set; } = 1;
    public GameStatus Status { get; private set; }

    public IReadOnlyList<string> SanMoves => _san;
    public IReadOnlyList<string> UciMoves => _uci;
    public bool IsInCheck => Board.IsKingInCheck(WhiteToMove);
    public bool IsGameOver => Status != GameStatus.Ongoing;

    /// <summary>true = white won, false = black won, null = draw or still playing.</summary>
    public bool? WhiteWon => Status == GameStatus.Checkmate ? !WhiteToMove : null;

    public static GameState NewGame() => FromFen(StartFen);

    public static GameState FromFen(string fen)
    {
        var parts = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4)
            throw new FormatException("FEN must have at least 4 fields.");

        var s = new GameState();
        var rows = parts[0].Split('/');
        if (rows.Length != 8)
            throw new FormatException("FEN board must have 8 ranks.");

        for (int r = 0; r < 8; r++)
        {
            int c = 0;
            foreach (char ch in rows[r])
            {
                if (char.IsDigit(ch)) { c += ch - '0'; continue; }
                if (c > 7) throw new FormatException("FEN rank too long.");
                s.Board[r, c++] = Piece.FromFenChar(ch) ?? throw new FormatException($"Bad FEN piece '{ch}'.");
            }
            if (c != 8) throw new FormatException("FEN rank must have 8 squares.");
        }

        if (s.Board.FindKing(true) is null || s.Board.FindKing(false) is null)
            throw new FormatException("Both kings must be on the board.");

        s.WhiteToMove = parts[1] switch
        {
            "w" => true,
            "b" => false,
            _ => throw new FormatException("Side to move must be 'w' or 'b'.")
        };

        foreach (char ch in parts[2])
        {
            s.Castling |= ch switch
            {
                'K' => CastlingRights.WhiteKingside,
                'Q' => CastlingRights.WhiteQueenside,
                'k' => CastlingRights.BlackKingside,
                'q' => CastlingRights.BlackQueenside,
                '-' => CastlingRights.None,
                _ => throw new FormatException("Bad castling field.")
            };
        }

        if (parts[3] != "-")
        {
            if (!Coordinate.TryParse(parts[3], out var ep)) throw new FormatException("Bad en passant field.");
            s.EnPassant = ep;
        }

        s.HalfmoveClock = parts.Length > 4 && int.TryParse(parts[4], out int h) ? h : 0;
        s.FullmoveNumber = parts.Length > 5 && int.TryParse(parts[5], out int f) ? Math.Max(1, f) : 1;

        s.RecordPosition();
        s.UpdateStatus();
        return s;
    }

    public string ToFen() => $"{PositionKey()} {HalfmoveClock} {FullmoveNumber}";

    private string PositionKey()
    {
        var sb = new StringBuilder(80);
        for (int r = 0; r < 8; r++)
        {
            int empty = 0;
            for (int c = 0; c < 8; c++)
            {
                if (Board[r, c] is { } p)
                {
                    if (empty > 0) { sb.Append(empty); empty = 0; }
                    sb.Append(p.FenChar);
                }
                else empty++;
            }
            if (empty > 0) sb.Append(empty);
            if (r < 7) sb.Append('/');
        }

        sb.Append(WhiteToMove ? " w " : " b ");
        if (Castling == CastlingRights.None) sb.Append('-');
        if (Castling.HasFlag(CastlingRights.WhiteKingside)) sb.Append('K');
        if (Castling.HasFlag(CastlingRights.WhiteQueenside)) sb.Append('Q');
        if (Castling.HasFlag(CastlingRights.BlackKingside)) sb.Append('k');
        if (Castling.HasFlag(CastlingRights.BlackQueenside)) sb.Append('q');
        sb.Append(' ').Append(EnPassant?.ToChessNotation() ?? "-");
        return sb.ToString();
    }

    /// <summary>Copy of the position. History is copied only when <paramref name="withHistory"/> is set.</summary>
    public GameState Clone(bool withHistory = true)
    {
        var s = new GameState
        {
            Board = Board.Clone(),
            WhiteToMove = WhiteToMove,
            Castling = Castling,
            EnPassant = EnPassant,
            HalfmoveClock = HalfmoveClock,
            FullmoveNumber = FullmoveNumber,
            Status = Status
        };
        if (withHistory)
        {
            s._san.AddRange(_san);
            s._uci.AddRange(_uci);
            foreach (var kv in _repetitions) s._repetitions[kv.Key] = kv.Value;
        }
        return s;
    }

    // ---------------- move generation ----------------

    public IEnumerable<Move> GetPseudoLegalMoves()
    {
        foreach (var (sq, piece) in Board.Pieces().ToList())
            if (piece.IsWhite == WhiteToMove)
                foreach (var m in piece.GetPseudoLegalMoves(this, sq))
                    yield return m;
    }

    public List<Move> GetLegalMoves() => GetPseudoLegalMoves().Where(m => !LeavesKingInCheck(m)).ToList();

    public List<Move> GetLegalMovesFrom(Coordinate from)
    {
        if (!from.IsOnBoard || Board[from] is not { } p || p.IsWhite != WhiteToMove || IsGameOver)
            return [];
        return p.GetPseudoLegalMoves(this, from).Where(m => !LeavesKingInCheck(m)).ToList();
    }

    private bool LeavesKingInCheck(Move m)
    {
        var b = Board.Clone();
        ApplyToBoard(b, m);
        return b.IsKingInCheck(WhiteToMove);
    }

    private static void ApplyToBoard(Board b, Move m)
    {
        var piece = b[m.From]!;
        b[m.From] = null;

        switch (m.Flag)
        {
            case MoveFlag.EnPassant:
                b[m.From.Row, m.To.Col] = null;
                break;
            case MoveFlag.CastleKingside:
                b[m.From.Row, 5] = b[m.From.Row, 7];
                b[m.From.Row, 7] = null;
                break;
            case MoveFlag.CastleQueenside:
                b[m.From.Row, 3] = b[m.From.Row, 0];
                b[m.From.Row, 0] = null;
                break;
        }

        b[m.To] = m.Promotion is { } promo ? Piece.Get(promo, piece.IsWhite) : piece;
    }

    // ---------------- validated move ----------------

    public MoveResult TryMakeMove(string uci) =>
        Models.Move.TryParseUci(uci, out var from, out var to, out var promo)
            ? TryMakeMove(from, to, promo)
            : MoveResult.Fail("Քայլի սխալ ձևաչափ։");

    public MoveResult TryMakeMove(Coordinate from, Coordinate to, PieceType? promotion = null)
    {
        if (IsGameOver)
            return MoveResult.Fail("Խաղն արդեն ավարտված է։");
        if (!from.IsOnBoard || !to.IsOnBoard)
            return MoveResult.Fail("Դաշտը տախտակից դուրս է։");
        if (from == to)
            return MoveResult.Fail("Քարը պետք է տեղաշարժվի։");
        if (Board[from] is not { } piece)
            return MoveResult.Fail("Այդ դաշտում քար չկա։");
        if (piece.IsWhite != WhiteToMove)
            return MoveResult.Fail($"Հիմա {(WhiteToMove ? "սպիտակների" : "սևերի")} քայլն է։");
        if (Board[to] is { } target && target.IsWhite == piece.IsWhite)
            return MoveResult.Fail("Չի կարելի վերցնել սեփական քարը։");

        var pseudo = piece.GetPseudoLegalMoves(this, from).Where(m => m.To == to).ToList();
        if (pseudo.Count == 0)
            return MoveResult.Fail("Այդ քարն այդպես չի քայլում։");

        var legal = pseudo.Where(m => !LeavesKingInCheck(m)).ToList();
        if (legal.Count == 0)
            return MoveResult.Fail(IsInCheck ? "Պետք է պաշտպանել թագավորը շախից։" : "Այդ քայլից հետո թագավորը կմնա շախի տակ։");

        Move move;
        if (legal.Any(m => m.Promotion is not null))
        {
            if (promotion is null)
                return MoveResult.Fail("Ընտրիր, թե ինչի է վերածվում զինվորը։");
            var match = legal.Where(m => m.Promotion == promotion).ToList();
            if (match.Count == 0)
                return MoveResult.Fail("Զինվորը կարող է դառնալ միայն թագուհի, նավակ, փիղ կամ ձի։");
            move = match[0];
        }
        else
        {
            move = legal[0];
        }

        string san = MakeMove(move);
        return new MoveResult(true, San: san, Move: move);
    }

    /// <summary>Applies a move that is known to be legal. Returns its SAN.</summary>
    public string MakeMove(Move move, bool updateStatus = true)
    {
        string san = updateStatus ? ToSanWithoutSuffix(move) : "";
        var piece = Board[move.From]!;
        bool capture = Board[move.To] is not null || move.Flag == MoveFlag.EnPassant;

        ApplyToBoard(Board, move);

        // Castling rights: king move loses both; rook leaving or being captured on a corner loses that side.
        if (piece.Type == PieceType.King)
            Castling &= piece.IsWhite ? ~(CastlingRights.WhiteKingside | CastlingRights.WhiteQueenside)
                                      : ~(CastlingRights.BlackKingside | CastlingRights.BlackQueenside);
        foreach (var sq in (Coordinate[])[move.From, move.To])
        {
            if (sq == new Coordinate(7, 7)) Castling &= ~CastlingRights.WhiteKingside;
            if (sq == new Coordinate(7, 0)) Castling &= ~CastlingRights.WhiteQueenside;
            if (sq == new Coordinate(0, 7)) Castling &= ~CastlingRights.BlackKingside;
            if (sq == new Coordinate(0, 0)) Castling &= ~CastlingRights.BlackQueenside;
        }

        // En passant square only if an enemy pawn can actually capture (keeps repetition detection exact).
        EnPassant = null;
        if (move.Flag == MoveFlag.DoublePawnPush)
        {
            var behind = new Coordinate((move.From.Row + move.To.Row) / 2, move.From.Col);
            bool enemyPawnBeside = new[] { -1, 1 }.Any(dc =>
                move.To.Offset(0, dc) is { IsOnBoard: true } n && Board[n] is { Type: PieceType.Pawn } p && p.IsWhite != piece.IsWhite);
            if (enemyPawnBeside) EnPassant = behind;
        }

        HalfmoveClock = piece.Type == PieceType.Pawn || capture ? 0 : HalfmoveClock + 1;
        if (!WhiteToMove) FullmoveNumber++;
        WhiteToMove = !WhiteToMove;

        if (!updateStatus)
            return san;

        RecordPosition();
        UpdateStatus();
        if (Status == GameStatus.Checkmate) san += "#";
        else if (IsInCheck) san += "+";

        _san.Add(san);
        _uci.Add(move.ToUci());
        return san;
    }

    private void RecordPosition()
    {
        string key = PositionKey();
        _repetitions[key] = _repetitions.GetValueOrDefault(key) + 1;
    }

    private void UpdateStatus()
    {
        if (!GetLegalMoves().Any())
            Status = IsInCheck ? GameStatus.Checkmate : GameStatus.Stalemate;
        else if (IsInsufficientMaterial())
            Status = GameStatus.InsufficientMaterial;
        else if (_repetitions.GetValueOrDefault(PositionKey()) >= 3)
            Status = GameStatus.ThreefoldRepetition;
        else if (HalfmoveClock >= 100)
            Status = GameStatus.FiftyMoveRule;
        else
            Status = GameStatus.Ongoing;
    }

    /// <summary>Neither side can ever mate: K v K, K+minor v K, K+B v K+B with same-colored bishops.</summary>
    public bool IsInsufficientMaterial()
    {
        var others = Board.Pieces().Where(x => x.Piece.Type != PieceType.King).ToList();
        if (others.Count == 0) return true;
        if (others.Any(x => x.Piece.Type is PieceType.Pawn or PieceType.Rook or PieceType.Queen)) return false;
        if (others.Count == 1) return true;
        return others.All(x => x.Piece.Type == PieceType.Bishop)
            && others.Select(x => x.Square.IsLightSquare).Distinct().Count() == 1;
    }

    /// <summary>Can <paramref name="white"/> ever deliver mate with its own material? (used for draws on timeout)</summary>
    public bool HasMatingMaterial(bool white)
    {
        var own = Board.Pieces().Where(x => x.Piece.IsWhite == white && x.Piece.Type != PieceType.King).ToList();
        if (own.Count == 0) return false;
        if (own.Count == 1 && own[0].Piece.Type is PieceType.Bishop or PieceType.Knight) return false;
        return true;
    }

    // ---------------- notation ----------------

    private string ToSanWithoutSuffix(Move m)
    {
        if (m.Flag == MoveFlag.CastleKingside) return "O-O";
        if (m.Flag == MoveFlag.CastleQueenside) return "O-O-O";

        var piece = Board[m.From]!;
        bool capture = Board[m.To] is not null || m.Flag == MoveFlag.EnPassant;
        var sb = new StringBuilder();

        if (piece.Type == PieceType.Pawn)
        {
            if (capture) sb.Append((char)('a' + m.From.Col)).Append('x');
            sb.Append(m.To.ToChessNotation());
            if (m.Promotion is { } p) sb.Append('=').Append(Piece.Get(p, true).SanLetter);
            return sb.ToString();
        }

        sb.Append(piece.SanLetter);
        var rivals = GetLegalMoves()
            .Where(o => o.To == m.To && o.From != m.From && Board[o.From]!.Type == piece.Type)
            .ToList();
        if (rivals.Count > 0)
        {
            if (rivals.All(o => o.From.Col != m.From.Col)) sb.Append((char)('a' + m.From.Col));
            else if (rivals.All(o => o.From.Row != m.From.Row)) sb.Append(8 - m.From.Row);
            else sb.Append(m.From.ToChessNotation());
        }
        if (capture) sb.Append('x');
        sb.Append(m.To.ToChessNotation());
        return sb.ToString();
    }
}
