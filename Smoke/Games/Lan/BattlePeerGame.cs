using System.Security.Cryptography;
using Smoke.Games.Battleship;
using Smoke.Games.Chess;

namespace Smoke.Games.Lan;

public sealed record Reveal(string Salt, Ship[] Fleet);

/// <summary>One player's side of a Battleship game. Lists only grow and values, once set, stay.</summary>
public sealed record BattleRecord(string? Commitment, int[] Shots, Answer[] Answers, bool Resigned, Reveal? Reveal)
{
    public static readonly BattleRecord Empty = new(null, [], [], false, null);
}

/// <summary>Our own side on disk. The answers follow from the fleet and are not stored.</summary>
public sealed record SavedBattle(Ship[]? Fleet, string? Salt, int[] Shots, bool Resigned, BattleRecord Theirs);

/// <summary>
/// Battleship over the network. Each computer keeps its ships to itself and answers the opponent's shots. Both send a
/// fingerprint of their fleet before the first shot and the fleet itself at the end, which exposes false answers.
/// </summary>
public sealed class BattlePeerGame(Guid id, string token, bool playsFirst, Guid opponentId, string opponentName, Uri opponentAddress)
    : PeerGame(id, token, playsFirst, opponentId, opponentName, opponentAddress)
{
    private readonly List<int> _shots = [];
    private string? _salt;
    private bool _resigned;
    private BattleRecord _theirs = BattleRecord.Empty;

    public override string Kind => GameKind.Battleship;
    public Ship[]? MyFleet { get; private set; }
    public IReadOnlyList<int> MyShots => _shots;
    public IReadOnlyList<int> EnemyShots => _theirs.Shots;
    public IReadOnlyList<Answer> AnswersToMe => _theirs.Answers;
    public bool OpponentReady => _theirs.Commitment is not null;
    public Ship[]? RevealedFleet => Verified == true ? _theirs.Reveal!.Fleet : null;
    public override int MoveCount => _shots.Count + _theirs.Shots.Length + (MyFleet is null ? 0 : 1) + (OpponentReady ? 1 : 0);

    private Answer[] MyAnswers => MyFleet is null ? [] : Fleet.Judge(MyFleet, _theirs.Shots);
    private bool FleetDestroyed => Fleet.IsDestroyed(_theirs.Answers) || Fleet.IsDestroyed(MyAnswers);
    private bool Fighting => MyFleet is not null && OpponentReady && !FleetDestroyed;

    public override bool MyTurn => Result is null && Fighting && _theirs.Answers.Length == _shots.Count
        && _shots.Count + (PlaysFirst ? 0 : 1) == _theirs.Shots.Length;

    /// <summary>Whether the opponent played honestly. Null until they have shown their fleet.</summary>
    public bool? Verified => _theirs.Reveal is not { } reveal ? null
        : Fleet.IsValid(reveal.Fleet) && Fleet.Commit(reveal.Fleet, reveal.Salt) == _theirs.Commitment
          && Fleet.Judge(reveal.Fleet, [.. _shots.Take(_theirs.Answers.Length)]).Zip(_theirs.Answers).All(p => Same(p.First, p.Second));

    public override GameResult? Result
    {
        get
        {
            var (me, them) = PlaysFirst ? ("white", "black") : ("black", "white");
            if (Verified == false) return new GameResult(me, "cheating");
            if (Fleet.IsDestroyed(_theirs.Answers)) return new GameResult(me, "sunk");
            if (Fleet.IsDestroyed(MyAnswers)) return new GameResult(them, "sunk");
            // When both resign at once, the player who went first loses, on both computers.
            if (_resigned && (PlaysFirst || !_theirs.Resigned)) return new GameResult(them, "resignation");
            if (_theirs.Resigned) return new GameResult(me, "resignation");
            return Abandoned ? new GameResult(null, "abandoned") : null;
        }
    }

    public bool Place(Ship[] fleet)
    {
        if (MyFleet is not null || Result is not null || !Fleet.IsValid(fleet)) return false;
        MyFleet = fleet;
        _salt = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        Version++;
        return true;
    }

    public bool Shoot(int cell)
    {
        if (!MyTurn || cell is < 0 or >= Fleet.Cells || _shots.Contains(cell)) return false;
        _shots.Add(cell);
        Version++;
        return true;
    }

    public override bool Resign()
    {
        if (Result is not null) return false;
        _resigned = true;
        Version++;
        return true;
    }

    public override GameSync ToSync() => new(Id, Token, Battle: new BattleRecord(
        MyFleet is null ? null : Fleet.Commit(MyFleet, _salt!), [.. _shots], MyAnswers, _resigned,
        // Only once nothing can be won with it any more.
        Result is not null && MyFleet is not null ? new Reveal(_salt!, MyFleet) : null));

    public override bool Merge(GameSync sync, out bool changed)
    {
        changed = false;
        if (sync.Battle is not { Shots: not null, Answers: not null } r || r.Answers.Any(a => a is null)) return false;
        var before = (Shots: _theirs.Shots.Length, Answers: _theirs.Answers.Length, Over: Result is not null);

        if (_theirs.Commitment is not null && r.Commitment is not null && r.Commitment != _theirs.Commitment) return false;
        if (!r.Shots.Zip(_theirs.Shots).All(p => p.First == p.Second)) return false;
        if (!r.Answers.Zip(_theirs.Answers).All(p => Same(p.First, p.Second))) return false;

        var next = _theirs with { Commitment = _theirs.Commitment ?? r.Commitment, Resigned = _theirs.Resigned || r.Resigned };
        if (r.Answers.Length > before.Answers)
        {
            if (r.Answers.Length > _shots.Count || !ArePossible(r.Answers)) return false;
            next = next with { Answers = r.Answers };
        }
        if (r.Shots.Length > before.Shots)
        {
            // One at a time, in turn, and only while both fleets are afloat.
            var shot = r.Shots[^1];
            var theirTurn = before.Shots + (PlaysFirst ? 1 : 0) == _shots.Count;
            if (r.Shots.Length != before.Shots + 1 || !theirTurn || MyFleet is null || next.Commitment is null || next.Answers.Length != _shots.Count
                || Fleet.IsDestroyed(next.Answers) || Fleet.IsDestroyed(MyAnswers)
                || shot is < 0 or >= Fleet.Cells || before.Shots > 0 && _theirs.Shots.Contains(shot)) return false;
            next = next with { Shots = r.Shots };
        }

        changed = next != _theirs;
        _theirs = next;
        if (_theirs.Reveal is null && r.Reveal is { Fleet: not null, Salt: not null } && Result is not null)
        {
            _theirs = _theirs with { Reveal = r.Reveal };
            changed = true;
        }
        // Our answer to a new shot, or our own fleet at the end, is news to the opponent.
        if (_theirs.Shots.Length > before.Shots || (Result is not null && !before.Over)) Version++;
        return true;
    }

    /// <summary>A ship can only sink with the shot that hits its last square. The rest is checked at the end.</summary>
    private bool ArePossible(Answer[] answers)
    {
        var hits = new HashSet<int>();
        for (var i = 0; i < answers.Length; i++)
        {
            if (answers[i].Hit) hits.Add(_shots[i]);
            if (answers[i].Sunk is { } ship && !(answers[i].Hit && ship.Contains(_shots[i]) && ship.All(hits.Contains))) return false;
        }
        return true;
    }

    private static bool Same(Answer a, Answer b) =>
        a.Hit == b.Hit && (a.Sunk is null ? b.Sunk is null : b.Sunk is not null && a.Sunk.SequenceEqual(b.Sunk));

    public override SavedPeerGame ToSaved() => Saved() with { Battle = new SavedBattle(MyFleet, _salt, [.. _shots], _resigned, _theirs) };

    public static BattlePeerGame Restore(SavedPeerGame s, SavedBattle b)
    {
        if (b.Fleet is not null && (!Fleet.IsValid(b.Fleet) || b.Salt is null)) throw new InvalidOperationException("The saved fleet is not valid.");
        var game = new BattlePeerGame(s.Id, s.Token, s.PlaysWhite, s.OpponentId, s.OpponentName, s.OpponentAddress)
        {
            MyFleet = b.Fleet, _salt = b.Salt, _resigned = b.Resigned, _theirs = b.Theirs,
        };
        game._shots.AddRange(b.Shots);
        game.MarkRestored();
        return game;
    }
}
