using Smoke.Games.Chess;
using Smoke.Games.Lan;
using Xunit;

namespace Smoke.Tests;

public class ChessPeerGameTests
{
    private readonly ChessPeerGame _white, _black;

    public ChessPeerGameTests()
    {
        var id = Guid.NewGuid();
        _white = new ChessPeerGame(id, "token", true, Guid.NewGuid(), "Black", new Uri("http://black"));
        _black = new ChessPeerGame(id, "token", false, Guid.NewGuid(), "White", new Uri("http://white"));
    }

    private void Exchange()
    {
        var (fromWhite, fromBlack) = (_white.ToSync(), _black.ToSync());
        Assert.True(_black.Merge(fromWhite, out _));
        Assert.True(_white.Merge(fromBlack, out _));
        Assert.Equal(_white.Result, _black.Result);
        Assert.Equal(_white.Chess.Fen, _black.Chess.Fen);
    }

    [Fact]
    public void Moves_travel_and_repeats_are_harmless()
    {
        Assert.False(_black.Move("e7e5"));
        Assert.True(_white.Move("e2e4"));
        Assert.False(_white.Move("d2d4"));
        Exchange();
        Exchange();
        Assert.True(_black.Move("e7e5"));
        Exchange();
        Assert.Equal(2, _white.Chess.Moves.Count);
    }

    [Fact]
    public void Cheating_records_are_refused()
    {
        var sync = _white.ToSync();
        Assert.False(_black.Merge(sync with { Moves = ["e2e5"] }, out _));
        Assert.False(_black.Merge(sync with { Moves = ["e2e4", "e7e5"] }, out _));
        Assert.False(_white.Merge(sync with { Moves = ["e2e4"] }, out _));
        // Accepting a draw nobody offered must not end the game.
        Assert.True(_black.Merge(sync with { Side = new SideRecord(Answered: 1, DrawAccepted: true) }, out _));
        Assert.Null(_black.Result);
    }

    [Fact]
    public void Simultaneous_resignations_give_both_players_the_same_result()
    {
        _white.Resign();
        _black.Resign();
        Exchange();
        Assert.Equal(new GameResult("black", "resignation"), _white.Result);
    }

    [Fact]
    public void Resigning_while_a_move_is_on_its_way_still_converges()
    {
        _white.Move("e2e4");
        _black.Resign();
        Exchange();
        Assert.Equal("white", _black.Result?.Winner);
    }

    [Fact]
    public void Draw_offers_can_be_declined_lapse_on_a_move_and_be_accepted()
    {
        Assert.True(_white.OfferDraw());
        Exchange();
        Assert.True(_black.AnswerDraw(false));
        Exchange();
        Assert.False(_white.DrawOfferedByMe);

        _white.Move("e2e4");
        _white.OfferDraw();
        Exchange();
        Assert.True(_black.DrawOfferedToMe);
        _black.Move("e7e5");
        Exchange();
        Assert.False(_white.DrawOfferedByMe);

        _black.OfferDraw();
        Exchange();
        Assert.True(_white.AnswerDraw(true));
        Exchange();
        Assert.Equal(new GameResult(null, "agreement"), _black.Result);
    }
}
