using Smoke.Games.Chess;
using Xunit;

namespace Smoke.Tests;

public class ChessTests
{
    // Reference node counts: https://www.chessprogramming.org/Perft_Results
    [Theory]
    [InlineData(Position.StartFen, 4, 197281)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 3, 97862)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", 5, 674624)]
    [InlineData("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", 4, 422333)]
    [InlineData("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", 3, 62379)]
    public void Move_generation_matches_reference_counts(string fen, int depth, long expected)
    {
        var position = Position.FromFen(fen);
        Assert.Equal(expected, Perft(position, depth));
        Assert.Equal(fen, position.ToFen());
    }

    private static long Perft(Position position, int depth)
    {
        // The incremental hash must always equal one computed from scratch.
        if (depth == 1) Assert.Equal(Position.FromFen(position.ToFen()).Hash, position.Hash);
        var moves = position.LegalMoves();
        if (depth == 1) return moves.Count;
        long nodes = 0;
        foreach (var move in moves)
        {
            var undo = position.Make(move);
            nodes += Perft(position, depth - 1);
            position.Unmake(move, undo);
        }
        return nodes;
    }

    [Fact]
    public void Scholars_mate_is_checkmate_with_correct_notation()
    {
        var game = Play("e2e4 e7e5 d1h5 b8c6 f1c4 g8f6 h5f7");
        Assert.Equal(new GameResult("white", "checkmate"), game.Outcome);
        Assert.Equal("e4 e5 Qh5 Nc6 Bc4 Nf6 Qxf7#", string.Join(' ', game.San));
        Assert.False(game.TryMove("e8f7"));
    }

    [Fact]
    public void Castling_en_passant_and_promotion_are_noted_correctly()
    {
        Assert.Equal("O-O", Play("e2e4 e7e5 g1f3 b8c6 f1c4 f8c5 e1g1").San[^1]);
        Assert.Equal("exd6", Play("e2e4 a7a6 e4e5 d7d5 e5d6").San[^1]);
        Assert.Equal("bxa8=N", Play("a2a4 b7b5 a4b5 a7a6 b5a6 c8b7 a6b7 h7h6 b7a8n").San[^1]);
    }

    [Fact]
    public void Two_knights_reaching_one_square_are_told_apart() =>
        Assert.Equal("Nbd2", Play("g1f3 a7a6 d2d3 b7b6 b1d2").San[^1]);

    [Fact]
    public void Threefold_repetition_is_a_draw() =>
        Assert.Equal("threefold repetition", Play("g1f3 g8f6 f3g1 f6g8 g1f3 g8f6 f3g1 f6g8").Outcome?.Reason);

    [Fact]
    public void Shortest_stalemate_is_a_draw() =>
        Assert.Equal(new GameResult(null, "stalemate"),
            Play("e2e3 a7a5 d1h5 a8a6 h5a5 h7h5 h2h4 a6h6 a5c7 f7f6 c7d7 e8f7 d7b7 d8d3 b7b8 d3h7 b8c8 f7g6 c8e6").Outcome);

    [Theory]
    [InlineData("8/8/4k3/8/8/3NK3/8/8 w - - 0 1", true)]
    [InlineData("8/8/4k3/8/8/3RK3/8/8 w - - 0 1", false)]
    [InlineData("8/8/4k3/8/8/2NNK3/8/8 w - - 0 1", false)]
    public void Insufficient_material_is_recognised(string fen, bool expected) =>
        Assert.Equal(expected, Position.FromFen(fen).HasInsufficientMaterial());

    [Theory]
    [InlineData(Level.Medium)]
    [InlineData(Level.Hard)]
    public void Engine_finds_mate_in_one(Level level) =>
        Assert.Equal("h5f7", Engine.ChooseMove(Play("e2e4 e7e5 d1h5 b8c6 f1c4 g8f6"), level).ToString());

    [Fact]
    public void Medium_engine_does_not_lose_to_easy_engine()
    {
        var game = new ChessGame();
        while (game.Outcome is null && game.Moves.Count < 200)
            Assert.True(game.TryMove(Engine.ChooseMove(game, game.WhiteToMove ? Level.Medium : Level.Easy).ToString()));
        Assert.NotEqual("black", game.Outcome?.Winner);
    }

    private static ChessGame Play(string moves) => ChessGame.Replay(moves.Split(' '));
}
