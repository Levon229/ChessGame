namespace ChessGame.Contracts;

public enum PlayerColor { White, Black }

public enum GamePhase { Waiting, Playing, Finished }

public enum GameResult { WhiteWins, BlackWins, Draw }

public enum EndReason
{
    Checkmate,
    Stalemate,
    FiftyMoveRule,
    ThreefoldRepetition,
    InsufficientMaterial,
    Timeout,
    TimeoutVsInsufficientMaterial,
    Resignation,
    Abandonment,
    DrawAgreement
}

/// <summary>Every reason the server can reject a request. The client turns these into text.</summary>
public enum GameError
{
    InvalidInput,
    GameNotFound,
    NotAPlayer,
    WaitingForOpponent,
    GameNotInProgress,
    GameNotFinished,
    NotYourTurn,
    TimeExpired,
    NoPiece,
    NotYourPiece,
    CaptureOwnPiece,
    IllegalPieceMove,
    LeavesKingInCheck,
    MustEscapeCheck,
    PromotionRequired,
    InvalidPromotion,
    NotConnected,
    ServerError
}
