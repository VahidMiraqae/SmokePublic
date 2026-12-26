using Smoke.Games.Chess;
using Smoke.Games.ConnectFour;

namespace Smoke.Games.Lan;

/// <summary>One player's knowledge of a Connect Four game: all drops of both players, and whether they resigned.</summary>
public sealed record FourRecord(int[] Drops, bool Resigned);

public sealed record SavedFour(int[] Drops, bool MineResigned, bool TheirsResigned);

public sealed class FourPeerGame(Guid id, string token, bool playsFirst, Guid opponentId, string opponentName, Uri opponentAddress)
    : PeerGame(id, token, playsFirst, opponentId, opponentName, opponentAddress)
{
    private readonly List<int> _drops = [];
    private bool _mineResigned, _theirsResigned;

    public override string Kind => GameKind.ConnectFour;
    public IReadOnlyList<int> Drops => _drops;
    public override int MoveCount => _drops.Count;
    public override bool MyTurn => Result is null && _drops.Count % 2 == (PlaysFirst ? 0 : 1);

    public override GameResult? Result
    {
        get
        {
            if (Four.Line(_drops) is not null) return new GameResult(_drops.Count % 2 == 1 ? "white" : "black", "line");
            if (_drops.Count == Four.Cells) return new GameResult(null, "full");
            var (first, second) = PlaysFirst ? (_mineResigned, _theirsResigned) : (_theirsResigned, _mineResigned);
            if (first) return new GameResult("black", "resignation");
            if (second) return new GameResult("white", "resignation");
            return Abandoned ? new GameResult(null, "abandoned") : null;
        }
    }

    public bool Drop(int column)
    {
        if (!MyTurn || !Four.CanDrop(_drops, column)) return false;
        _drops.Add(column);
        Version++;
        return true;
    }

    public override bool Resign()
    {
        if (Result is not null) return false;
        _mineResigned = true;
        Version++;
        return true;
    }

    public override GameSync ToSync() => new(Id, Token, Four: new FourRecord([.. _drops], _mineResigned));

    public override bool Merge(GameSync sync, out bool changed)
    {
        changed = false;
        if (sync.Four is not { Drops: { } drops } record || !drops.Zip(_drops).All(p => p.First == p.Second)) return false;
        if (drops.Length > _drops.Count)
        {
            // The opponent can only ever be one move ahead, and only on their own turn.
            var myTurn = _drops.Count % 2 == (PlaysFirst ? 0 : 1);
            if (drops.Length != _drops.Count + 1 || myTurn || !Four.CanDrop(_drops, drops[^1])) return false;
            _drops.Add(drops[^1]);
            changed = true;
        }
        if (record.Resigned && !_theirsResigned) _theirsResigned = changed = true;
        return true;
    }

    public override SavedPeerGame ToSaved() => Saved() with { Four = new SavedFour([.. _drops], _mineResigned, _theirsResigned) };

    public static FourPeerGame Restore(SavedPeerGame s, SavedFour four)
    {
        if (!ConnectFour.Four.IsLegal(four.Drops)) throw new InvalidOperationException("The saved drops are not a legal game.");
        var game = new FourPeerGame(s.Id, s.Token, s.PlaysWhite, s.OpponentId, s.OpponentName, s.OpponentAddress)
        {
            _mineResigned = four.MineResigned, _theirsResigned = four.TheirsResigned,
        };
        game._drops.AddRange(four.Drops);
        game.MarkRestored();
        return game;
    }
}
