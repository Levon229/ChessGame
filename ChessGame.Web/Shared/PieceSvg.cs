using ChessGame.Logic.Models;
using Microsoft.AspNetCore.Components;

namespace ChessGame.Web.Shared;

/// <summary>Original flat SVG piece set (45×45). Colors come from CSS (.pc.w / .pc.b).</summary>
public static class PieceSvg
{
    private const string Base = "<path d='M10.5 37.5h24a2 2 0 0 1 2 2v2h-28v-2a2 2 0 0 1 2-2z'/>";
    private const string Band = "<path d='M12.5 31h20l1.5 6.5h-23z'/>";

    private static readonly Dictionary<PieceType, string> Shapes = new()
    {
        [PieceType.Pawn] =
            "<g class='f'><circle cx='22.5' cy='11.5' r='5'/>" +
            "<path d='M17.5 18h10a1.5 1.5 0 0 1 0 3h-1c1.5 4 4 9 6 16.5h-19c2-7.5 4.5-12.5 6-16.5h-2a1.5 1.5 0 0 1 0-3z'/>" + Base + "</g>",

        [PieceType.Rook] =
            "<g class='f'><path d='M11.5 8h4.5v3h3V8h7v3h3V8h4.5v7l-3 2.5v14l3 6h-23l3-6v-14l-3-2.5z'/>" + Base + "</g>" +
            "<g class='d'><path d='M14.5 17.5h16M14.5 31.5h16'/></g>",

        [PieceType.Bishop] =
            "<g class='f'><circle cx='22.5' cy='7' r='2.6'/>" +
            "<path d='M22.5 9.6c-5.5 4-8.5 9.5-6.8 14.6.8 2.4 2.3 3.3 2.3 3.3h9s1.5-.9 2.3-3.3c1.7-5.1-1.3-10.6-6.8-14.6z'/>" +
            "<path d='M17.5 27.5h10l1 3c2.5 2 4.5 4.5 5.5 7h-23c1-2.5 3-5 5.5-7z'/>" + Base + "</g>" +
            "<g class='d'><path d='M25.5 14.5l-4.5 5M22.5 17v5M20 19.5h5'/></g>",

        [PieceType.Knight] =
            "<g class='f'><path d='M21.5 7.5l3 3.5c7 1.5 12 8.5 11 26.5h-20c-.5-6.5 3.5-9.5 6.5-13.5-2.5 1.5-5 2-7.5 3.5-1.8 1-3.6.4-4.4-1.2-.8-1.7.1-3.2 1.4-4.6 3-3.2 5-6.7 7-9.2l-1.5-4.5z'/>" + Base + "</g>" +
            "<g class='e'><circle cx='19.3' cy='15.5' r='1.3'/></g>" +
            "<g class='d'><path d='M27 12.5c4 3 6 8.5 6 15'/></g>",

        [PieceType.Queen] =
            "<g class='f'><circle cx='9' cy='13' r='2.4'/><circle cx='15.6' cy='9.3' r='2.4'/><circle cx='22.5' cy='7.8' r='2.4'/>" +
            "<circle cx='29.4' cy='9.3' r='2.4'/><circle cx='36' cy='13' r='2.4'/>" +
            "<path d='M9.5 15.5l3.5 15.5h19l3.5-15.5-6.5 8.5-3.5-12-3 11.5-3-11.5-3.5 12z'/>" + Band + Base + "</g>" +
            "<g class='d'><path d='M13.5 34h18'/></g>",

        [PieceType.King] =
            "<g class='f'><path d='M21 3.5h3v3h3v3h-3v4h-3v-4h-3v-3h3z'/>" +
            "<path d='M22.5 13.5c-3 0-4 3-4 5 0 0-6-4.2-10.2 0-3.6 3.6 0 9.2 4.2 12.5h20c4.2-3.3 7.8-8.9 4.2-12.5-4.2-4.2-10.2 0-10.2 0 0-2-1-5-4-5z'/>" +
            Band + Base + "</g>" +
            "<g class='d'><path d='M22.5 18.5v12M13.5 34h18'/></g>"
    };

    public static MarkupString Get(PieceType type) =>
        new($"<svg viewBox='0 0 45 45' aria-hidden='true'>{Shapes[type]}</svg>");
}
