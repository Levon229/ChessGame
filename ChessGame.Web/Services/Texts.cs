using ChessGame.Contracts;
using ChessGame.Logic.Models;

namespace ChessGame.Web.Services;

/// <summary>All user-facing wording in one place. The server only sends codes.</summary>
public static class Texts
{
    public static string Error(GameError error) => error switch
    {
        GameError.InvalidInput => "Սխալ տվյալներ։",
        GameError.GameNotFound => "Այդպիսի խաղ չկա կամ արդեն փակվել է։",
        GameError.NotAPlayer => "Դու այս խաղում խաղացող չես։",
        GameError.WaitingForOpponent => "Սպասում ենք հակառակորդին։",
        GameError.GameNotInProgress => "Խաղը չի ընթանում։",
        GameError.GameNotFinished => "Խաղը դեռ չի ավարտվել։",
        GameError.NotYourTurn => "Հիմա քո հերթը չէ։",
        GameError.TimeExpired => "Ժամանակդ սպառվեց։",
        GameError.NoPiece => "Այդ դաշտում քար չկա։",
        GameError.NotYourPiece => "Այդ քարը քոնը չէ։",
        GameError.CaptureOwnPiece => "Չի կարելի վերցնել սեփական քարը։",
        GameError.IllegalPieceMove => "Այդ քարն այդպես չի քայլում։",
        GameError.LeavesKingInCheck => "Այդ քայլից հետո թագավորը կմնա շախի տակ։",
        GameError.MustEscapeCheck => "Պետք է պաշտպանել թագավորը շախից։",
        GameError.PromotionRequired => "Ընտրիր, թե ինչի է վերածվում զինվորը։",
        GameError.InvalidPromotion => "Զինվորը կարող է դառնալ միայն թագուհի, նավակ, փիղ կամ ձի։",
        GameError.NotConnected => "Կապ չկա սերվերի հետ։",
        _ => "Սերվերի սխալ։"
    };

    public static string Result(GameResult result) => result switch
    {
        GameResult.WhiteWins => "1-0 · Սպիտակները հաղթեցին",
        GameResult.BlackWins => "0-1 · Սևերը հաղթեցին",
        _ => "½-½ · Ոչ-ոքի"
    };

    /// <param name="loser">Name of the player who lost (used for resign/abandon).</param>
    public static string Reason(EndReason reason, string? loser) => reason switch
    {
        EndReason.Checkmate => "Մատ",
        EndReason.Stalemate => "Պատ",
        EndReason.FiftyMoveRule => "50 քայլի կանոն",
        EndReason.ThreefoldRepetition => "Եռակի կրկնություն",
        EndReason.InsufficientMaterial => "Մատի համար նյութ չկա",
        EndReason.Timeout => "Ժամանակը սպառվեց",
        EndReason.TimeoutVsInsufficientMaterial => "Ժամանակը սպառվեց, բայց մատի համար նյութ չկա",
        EndReason.Resignation => $"{loser}-ը հանձնվեց",
        EndReason.Abandonment => $"{loser}-ը լքեց խաղը",
        _ => "Համաձայնեցված ոչ-ոքի"
    };

    public static string TimeControl(int minutes, int increment) => minutes == 0 ? "∞ Առանց ժամի" : $"{minutes}+{increment}";

    public static PieceColor ToPiece(this PlayerColor color) => color == PlayerColor.White ? PieceColor.White : PieceColor.Black;
    public static PlayerColor Opposite(this PlayerColor color) => color == PlayerColor.White ? PlayerColor.Black : PlayerColor.White;
}
