using ChessGame.Logic.Models;
using ChessGame.Logic.Notation;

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

/// <summary>
/// A chess game: current position, move history and result.
/// Validates moves against all FIDE rules. Notation lives in <see cref="Fen"/> and <see cref="San"/>.
/// </summary>
public sealed class GameState
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private readonly List<string> _san = [];
    private readonly List<string> _uci = [];
    private readonly Dictionary<string, int> _repetitions = [];

    internal GameState() { }

    public Board Board { get; internal set; } = new();
    public PieceColor SideToMove { get; internal set; }
    public CastlingRights Castling { get; internal set; }
    public Coordinate? EnPassant { get; internal set; }
    public int HalfmoveClock { get; internal set; }
    public int FullmoveNumber { get; internal set; } = 1;
    public GameStatus Status { get; private set; }

    public IReadOnlyList<string> SanMoves => _san;
    public IReadOnlyList<string> UciMoves => _uci;
    public bool IsInCheck => Board.IsKingInCheck(SideToMove);
    public bool IsGameOver => Status != GameStatus.Ongoing;

    /// <summary>The winner after checkmate; null for a draw or a game still in progress.</summary>
    public PieceColor? Winner => Status == GameStatus.Checkmate ? SideToMove.Opposite() : null;

    public static GameState NewGame() => FromFen(StartFen);

    public static GameState FromFen(string fen)
    {
        var state = Fen.Parse(fen);
        state.RecordPosition();
        state.UpdateStatus();
        return state;
    }

    public string ToFen() => Fen.Write(this);

    /// <summary>Copy of the position. History is copied only when <paramref name="withHistory"/> is set.</summary>
    public GameState Clone(bool withHistory = true)
    {
        var copy = new GameState
        {
            Board = Board.Clone(),
            SideToMove = SideToMove,
            Castling = Castling,
            EnPassant = EnPassant,
            HalfmoveClock = HalfmoveClock,
            FullmoveNumber = FullmoveNumber,
            Status = Status
        };
        if (withHistory)
        {
            copy._san.AddRange(_san);
            copy._uci.AddRange(_uci);
            foreach (var (key, count) in _repetitions) copy._repetitions[key] = count;
        }
        return copy;
    }

    // ---------------- move generation ----------------

    public IEnumerable<Move> GetPseudoLegalMoves()
    {
        foreach (var (square, piece) in Board.Pieces().ToList())
            if (piece.Color == SideToMove)
                foreach (var move in piece.GetPseudoLegalMoves(this, square))
                    yield return move;
    }

    public List<Move> GetLegalMoves() => GetPseudoLegalMoves().Where(IsLegal).ToList();

    public List<Move> GetLegalMovesFrom(Coordinate from)
    {
        if (IsGameOver || !from.IsOnBoard || Board[from] is not { } piece || piece.Color != SideToMove)
            return [];
        return piece.GetPseudoLegalMoves(this, from).Where(IsLegal).ToList();
    }

    private bool IsLegal(Move move)
    {
        var board = Board.Clone();
        ApplyToBoard(board, move);
        return !board.IsKingInCheck(SideToMove);
    }

    private static void ApplyToBoard(Board board, Move move)
    {
        var piece = board[move.From]!;
        board[move.From] = null;

        int row = move.From.Row;
        switch (move.Flag)
        {
            case MoveFlag.EnPassant:
                board[row, move.To.Col] = null;
                break;
            case MoveFlag.CastleKingside:
                (board[row, 5], board[row, 7]) = (board[row, 7], null);
                break;
            case MoveFlag.CastleQueenside:
                (board[row, 3], board[row, 0]) = (board[row, 0], null);
                break;
        }

        board[move.To] = move.Promotion is { } promotion ? Piece.Get(promotion, piece.Color) : piece;
    }

    // ---------------- making moves ----------------

    public MoveResult TryMakeMove(string uci) =>
        Move.TryParseUci(uci, out var from, out var to, out var promotion)
            ? TryMakeMove(from, to, promotion)
            : MoveResult.Fail(MoveError.InvalidFormat);

    public MoveResult TryMakeMove(Coordinate from, Coordinate to, PieceType? promotion = null)
    {
        if (IsGameOver) return MoveResult.Fail(MoveError.GameOver);
        if (!from.IsOnBoard || !to.IsOnBoard || from == to) return MoveResult.Fail(MoveError.InvalidFormat);
        if (Board[from] is not { } piece) return MoveResult.Fail(MoveError.NoPiece);
        if (piece.Color != SideToMove) return MoveResult.Fail(MoveError.WrongSideToMove);
        if (Board[to]?.Color == piece.Color) return MoveResult.Fail(MoveError.CaptureOwnPiece);

        var candidates = piece.GetPseudoLegalMoves(this, from).Where(m => m.To == to).ToList();
        if (candidates.Count == 0) return MoveResult.Fail(MoveError.IllegalPieceMove);

        var legal = candidates.Where(IsLegal).ToList();
        if (legal.Count == 0)
            return MoveResult.Fail(IsInCheck ? MoveError.MustEscapeCheck : MoveError.LeavesKingInCheck);

        bool isPromotion = legal[0].Promotion is not null;
        if (isPromotion && promotion is null) return MoveResult.Fail(MoveError.PromotionRequired);

        var move = isPromotion ? legal.FirstOrDefault(m => m.Promotion == promotion) : legal[0];
        if (isPromotion && move.Promotion is null) return MoveResult.Fail(MoveError.InvalidPromotion);

        return new MoveResult(MoveError.None, MakeMove(move), move);
    }

    /// <summary>Applies a move that is known to be legal and returns its SAN.</summary>
    /// <param name="track">false skips history and game-end checks (used for fast search/perft).</param>
    public string MakeMove(Move move, bool track = true)
    {
        string san = track ? San.Format(this, move) : "";
        var piece = Board[move.From]!;
        bool capture = Board[move.To] is not null || move.Flag == MoveFlag.EnPassant;

        ApplyToBoard(Board, move);
        UpdateCastlingRights(piece, move);
        EnPassant = move.Flag == MoveFlag.DoublePawnPush && EnemyPawnBeside(move.To, piece.Color)
            ? new Coordinate((move.From.Row + move.To.Row) / 2, move.From.Col)
            : null;
        HalfmoveClock = piece.Type == PieceType.Pawn || capture ? 0 : HalfmoveClock + 1;
        if (SideToMove == PieceColor.Black) FullmoveNumber++;
        SideToMove = SideToMove.Opposite();

        if (!track) return san;

        RecordPosition();
        UpdateStatus();
        san += Status == GameStatus.Checkmate ? "#" : IsInCheck ? "+" : "";
        _san.Add(san);
        _uci.Add(move.ToUci());
        return san;
    }

    private void UpdateCastlingRights(Piece piece, Move move)
    {
        if (piece.Type == PieceType.King)
            Castling &= piece.Color == PieceColor.White
                ? ~(CastlingRights.WhiteKingside | CastlingRights.WhiteQueenside)
                : ~(CastlingRights.BlackKingside | CastlingRights.BlackQueenside);

        // A rook leaving its corner, or being captured there, loses that side.
        foreach (var square in (Coordinate[])[move.From, move.To])
        {
            Castling &= square switch
            {
                { Row: 7, Col: 7 } => ~CastlingRights.WhiteKingside,
                { Row: 7, Col: 0 } => ~CastlingRights.WhiteQueenside,
                { Row: 0, Col: 7 } => ~CastlingRights.BlackKingside,
                { Row: 0, Col: 0 } => ~CastlingRights.BlackQueenside,
                _ => CastlingRights.All
            };
        }
    }

    /// <summary>En passant is only recorded when it can actually be played (keeps repetition detection exact).</summary>
    private bool EnemyPawnBeside(Coordinate square, PieceColor mover) =>
        new[] { -1, 1 }.Any(dc => square.Offset(0, dc) is { IsOnBoard: true } n
            && Board[n] is { Type: PieceType.Pawn } p && p.Color != mover);

    // ---------------- game end ----------------

    private void RecordPosition()
    {
        string key = Fen.PositionKey(this);
        _repetitions[key] = _repetitions.GetValueOrDefault(key) + 1;
    }

    private void UpdateStatus()
    {
        if (GetLegalMoves().Count == 0)
            Status = IsInCheck ? GameStatus.Checkmate : GameStatus.Stalemate;
        else if (IsInsufficientMaterial())
            Status = GameStatus.InsufficientMaterial;
        else if (_repetitions.GetValueOrDefault(Fen.PositionKey(this)) >= 3)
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

    /// <summary>Could <paramref name="color"/> ever deliver mate with its own material? Decides draws on timeout.</summary>
    public bool HasMatingMaterial(PieceColor color)
    {
        var own = Board.Pieces().Where(x => x.Piece.Color == color && x.Piece.Type != PieceType.King).ToList();
        return own.Count > 1 || (own.Count == 1 && own[0].Piece.Type is not (PieceType.Bishop or PieceType.Knight));
    }
}
