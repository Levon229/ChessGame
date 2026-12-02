using ChessGame.Contracts;
using ChessGame.Logic;
using ChessGame.Logic.Models;

namespace ChessGame.Server.Game;

/// <summary>Translates between the domain (ChessGame.Logic) and the wire contracts.</summary>
public static class Mapping
{
    public static PlayerColor ToContract(this PieceColor color) =>
        color == PieceColor.White ? PlayerColor.White : PlayerColor.Black;

    public static PieceColor ToDomain(this PlayerColor color) =>
        color == PlayerColor.White ? PieceColor.White : PieceColor.Black;

    public static GameResult WinFor(PieceColor color) =>
        color == PieceColor.White ? GameResult.WhiteWins : GameResult.BlackWins;

    public static GameError ToContract(this MoveError error) => error switch
    {
        MoveError.GameOver => GameError.GameNotInProgress,
        MoveError.NoPiece => GameError.NoPiece,
        MoveError.WrongSideToMove => GameError.NotYourPiece,
        MoveError.CaptureOwnPiece => GameError.CaptureOwnPiece,
        MoveError.IllegalPieceMove => GameError.IllegalPieceMove,
        MoveError.LeavesKingInCheck => GameError.LeavesKingInCheck,
        MoveError.MustEscapeCheck => GameError.MustEscapeCheck,
        MoveError.PromotionRequired => GameError.PromotionRequired,
        MoveError.InvalidPromotion => GameError.InvalidPromotion,
        _ => GameError.InvalidInput
    };

    public static EndReason ToEndReason(this GameStatus status) => status switch
    {
        GameStatus.Checkmate => EndReason.Checkmate,
        GameStatus.Stalemate => EndReason.Stalemate,
        GameStatus.FiftyMoveRule => EndReason.FiftyMoveRule,
        GameStatus.ThreefoldRepetition => EndReason.ThreefoldRepetition,
        _ => EndReason.InsufficientMaterial
    };
}
