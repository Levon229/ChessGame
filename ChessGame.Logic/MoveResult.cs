using ChessGame.Logic.Models;

namespace ChessGame.Logic;

/// <summary>Why a move was rejected. The engine returns codes; the UI decides how to word them.</summary>
public enum MoveError
{
    None,
    InvalidFormat,
    GameOver,
    NoPiece,
    WrongSideToMove,
    CaptureOwnPiece,
    IllegalPieceMove,
    LeavesKingInCheck,
    MustEscapeCheck,
    PromotionRequired,
    InvalidPromotion
}

public sealed record MoveResult(MoveError Error, string? San = null, Move? Move = null)
{
    public bool Success => Error == MoveError.None;

    public static MoveResult Fail(MoveError error) => new(error);
}
