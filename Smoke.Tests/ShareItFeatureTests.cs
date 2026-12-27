using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Smoke.Peers;
using Smoke.ShareIt;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// Runs ShareIt between two real peer listeners on loopback: one machine offers a note or an installer file, the
/// other is asked to agree. Nothing may be written on the receiving side until somebody agrees there.
/// </summary>
public sealed class ShareItFeatureTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-shareit-tests", Guid.NewGuid().ToString("N"));

    private PeerIdentity _idA = null!;
    private PeerIdentity _idB = null!;
    private Smoke.Storage.IKvStore _kvA = null!;
    private Smoke.Storage.IKvStore _kvB = null!;
    private ShareItStore _storeA = null!;
    private ShareItStore _storeB = null!;
    private FakeNotesModule _notesA = null!;
    private FakeNotesModule _notesB = null!;
    private ShareModuleRegistry _modulesA = null!;
    private ShareModuleRegistry _modulesB = null!;
    private ShareItFeature _shareA = null!;
    private ShareItFeature _shareB = null!;
    private PeerServer _serverA = null!;
    private PeerServer _serverB = null!;
    private int _portB;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        _idA = new PeerIdentity(Path.Combine(_root, "a"));
        _idA.Rename("Alice");
        _idB = new PeerIdentity(Path.Combine(_root, "b"));
        _idB.Rename("Bob");

        // Each machine gets its own store, as it would in its own workspace: the history is a stored key, so the two
        // sides must not share one.
        _kvA = Smoke.Storage.KvStores.Open(Path.Combine(_root, "a"));
        _storeA = new ShareItStore(_kvA, Path.Combine(_root, "a"));
        _kvB = Smoke.Storage.KvStores.Open(Path.Combine(_root, "b"));
        _storeB = new ShareItStore(_kvB, Path.Combine(_root, "b"));
        _notesA = new FakeNotesModule();
        _notesB = new FakeNotesModule();
        _modulesA = Modules(_storeA, _notesA);
        _modulesB = Modules(_storeB, _notesB);

        var registryA = new PeerRegistry();
        var registryB = new PeerRegistry();
        _shareA = new ShareItFeature(_storeA, _modulesA, _idA, registryA);
        _shareB = new ShareItFeature(_storeB, _modulesB, _idB, registryB);

        var portA = FreePort();
        _portB = FreePort();
        _serverA = new PeerServer(_idA, new[] { _shareA }, portA, "127.0.0.1");
        _serverB = new PeerServer(_idB, new[] { _shareB }, _portB, "127.0.0.1");
        Assert.Null(await _serverA.StartAsync());
        Assert.Null(await _serverB.StartAsync());

        registryA.Seen(_idB.Id, "Bob", "127.0.0.1", _portB);
        registryB.Seen(_idA.Id, "Alice", "127.0.0.1", portA);
    }

    public async Task DisposeAsync()
    {
        await _serverA.DisposeAsync();
        await _serverB.DisposeAsync();
        _kvA.Dispose();
        _kvB.Dispose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    [Fact]
    public async Task An_offer_waits_on_both_machines_until_the_member_answers()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "notes", "n1");

        Assert.Equal(ShareStatus.Waiting, sent.Status);
        Assert.Null(sent.Error);

        var outgoing = _storeA.FindOutgoing(sent.Id);
        Assert.Equal("Bob", outgoing!.PeerName);
        Assert.Equal("Notes", outgoing.ModuleTitle);
        Assert.Equal("Shopping list", outgoing.Title);

        var offer = Assert.Single(_storeB.Pending());
        Assert.Equal(sent.Id, offer.Id);
        Assert.Equal("Alice", offer.PeerName);
        Assert.Equal("Shopping list", offer.Title);
        Assert.Contains("milk", offer.Data);
        Assert.Equal(ShareDecision.Pending, offer.Decision);
        Assert.Empty(_notesB.Applied);
    }

    [Fact]
    public async Task Agreeing_adds_the_data_on_the_receiving_pc_and_tells_the_sender()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "notes", "n1");

        var agreed = await _shareB.AcceptAsync(sent.Id);

        Assert.Equal(ShareDecision.Accepted, agreed.Decision);
        Assert.Equal("Shopping list", agreed.ResultLabel);
        Assert.NotNull(agreed.DecidedUtc);
        Assert.Empty(_storeB.Pending());

        var applied = Assert.Single(_notesB.Applied);
        Assert.Equal("Alice", applied.PeerName);
        Assert.Equal("Shopping list", applied.Title);

        var outgoing = _storeA.FindOutgoing(sent.Id);
        Assert.Equal(ShareStatus.Accepted, outgoing!.Status);
        Assert.NotNull(outgoing.AnsweredUtc);
    }

    [Fact]
    public async Task Declining_adds_nothing_on_the_receiving_pc()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "notes", "n1");

        var declined = await _shareB.DeclineAsync(sent.Id);

        Assert.Equal(ShareDecision.Declined, declined.Decision);
        Assert.Empty(_notesB.Applied);
        Assert.Equal(ShareStatus.Declined, _storeA.FindOutgoing(sent.Id)!.Status);
    }

    [Fact]
    public async Task Answering_the_same_offer_twice_is_refused()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "notes", "n1");
        await _shareB.AcceptAsync(sent.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _shareB.DeclineAsync(sent.Id));
        Assert.Single(_notesB.Applied);
        Assert.Equal(ShareStatus.Accepted, _storeA.FindOutgoing(sent.Id)!.Status);
    }

    [Fact]
    public async Task An_installer_waits_in_the_pending_folder_and_is_only_kept_once_agreed()
    {
        var bytes = Encoding.UTF8.GetBytes(new string('M', 4096));
        var sent = await _shareA.SendAsync(_idB.Id, "installers", FileAt("setup.exe", bytes));

        var offer = Assert.Single(_storeB.Pending());
        Assert.Equal("setup.exe", offer.FileName);
        Assert.Equal(bytes.LongLength, offer.FileSize);
        Assert.True(File.Exists(Path.Combine(_storeB.PendingFolderFor(sent.Id), "setup.exe")));

        var agreed = await _shareB.AcceptAsync(sent.Id);

        var kept = _storeB.InstallerPathFor(agreed);
        Assert.StartsWith(_storeB.InstallersFolder, kept);
        Assert.True(File.Exists(kept));
        Assert.Equal(bytes, File.ReadAllBytes(kept));
        Assert.False(Directory.Exists(_storeB.PendingFolderFor(sent.Id)));

        // The file this PC kept can be offered on to a third machine.
        Assert.Contains(_modulesB.Find("installers").Items(), item => item.Title == "setup.exe");
    }

    [Fact]
    public async Task Declining_an_installer_throws_its_file_away()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "installers", FileAt("setup.exe", Encoding.UTF8.GetBytes("installer")));
        Assert.True(Directory.Exists(_storeB.PendingFolderFor(sent.Id)));

        var declined = await _shareB.DeclineAsync(sent.Id);

        Assert.False(Directory.Exists(_storeB.PendingFolderFor(sent.Id)));
        Assert.False(File.Exists(_storeB.InstallerPathFor(declined)));
        Assert.Empty(_storeB.Pending());
    }

    [Fact]
    public async Task The_install_button_refuses_a_file_this_pc_never_kept()
    {
        var noteOffer = await _shareA.SendAsync(_idB.Id, "notes", "n1");
        await _shareB.AcceptAsync(noteOffer.Id);
        Assert.Throws<InvalidOperationException>(() => _shareB.Install(noteOffer.Id));

        var fileOffer = await _shareA.SendAsync(_idB.Id, "installers", FileAt("tool.msi", Encoding.UTF8.GetBytes("msi")));
        await _shareB.AcceptAsync(fileOffer.Id);
        File.Delete(_storeB.InstallerPathFor(_storeB.FindReceived(fileOffer.Id)!));
        Assert.Throws<InvalidOperationException>(() => _shareB.Install(fileOffer.Id));

        Assert.Throws<KeyNotFoundException>(() => _shareB.Install("nobody"));
    }

    [Fact]
    public async Task Forgetting_an_agreed_installer_takes_the_file_out_again()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "installers", FileAt("setup.exe", Encoding.UTF8.GetBytes("exe")));
        await _shareB.AcceptAsync(sent.Id);
        var kept = _storeB.InstallerPathFor(_storeB.FindReceived(sent.Id)!);
        Assert.True(File.Exists(kept));

        _storeB.Forget(sent.Id);

        Assert.False(File.Exists(kept));
        Assert.Null(_storeB.FindReceived(sent.Id));
    }

    [Fact]
    public async Task Two_members_offering_the_same_file_name_keep_their_own_copy()
    {
        var fromAlice = await _shareA.SendAsync(_idB.Id, "installers", FileAt("setup.exe", Encoding.UTF8.GetBytes("from alice")));
        var strangerOffer = Offer(new
        {
            moduleId = "installers",
            title = "setup.exe",
            fileName = "setup.exe",
            fileData = Convert.ToBase64String(Encoding.UTF8.GetBytes("from stranger")),
        });
        await _shareB.HandleAsync(strangerOffer);

        var a = await _shareB.AcceptAsync(fromAlice.Id);
        var b = await _shareB.AcceptAsync(strangerOffer.Id);

        Assert.Equal("from alice", Encoding.UTF8.GetString(File.ReadAllBytes(_storeB.InstallerPathFor(a))));
        Assert.Equal("from stranger", Encoding.UTF8.GetString(File.ReadAllBytes(_storeB.InstallerPathFor(b))));
        Assert.Equal(2, _modulesB.Find("installers").Items().Count(item => item.Title == "setup.exe"));
    }

    [Fact]
    public async Task An_offer_for_a_module_or_a_file_this_smoke_does_not_take_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(Offer(new
        {
            moduleId = "vault",
            title = "Keys",
            data = "{}",
        })));

        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(Offer(new
        {
            moduleId = "notes",
            title = "   ",
            data = "{}",
        })));

        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(Offer(new
        {
            moduleId = "notes",
            title = "Empty",
            data = "",
        })));

        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(Offer(new
        {
            moduleId = "installers",
            title = "notes.txt",
            fileName = "notes.txt",
            fileData = Convert.ToBase64String(Encoding.UTF8.GetBytes("text")),
        })));

        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(Offer(new
        {
            moduleId = "installers",
            title = "broken.exe",
            fileName = "broken.exe",
            fileData = "not base64",
        })));

        Assert.Empty(_storeB.Feed().Incoming);
        Assert.Empty(_notesB.Applied);
    }

    [Fact]
    public async Task An_installer_bigger_than_one_peer_message_can_carry_is_refused_before_it_is_decoded()
    {
        var tooBig = new string('A', (int)(InstallerShareModule.MaxFileBytes / 3 * 4 + 100));

        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(Offer(new
        {
            moduleId = "installers",
            title = "huge.exe",
            fileName = "huge.exe",
            fileData = tooBig,
        })));

        Assert.Empty(_storeB.Pending());
    }

    [Fact]
    public async Task An_offer_is_only_stored_once_and_an_answer_needs_a_share_this_smoke_sent()
    {
        var envelope = Offer(new { moduleId = "notes", title = "Once", data = """{"body":"x"}""" });
        await _shareB.HandleAsync(envelope);
        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(envelope));
        Assert.Single(_storeB.Feed().Incoming);

        var stranger = Answer(ShareItFeature.AcceptKind, Guid.NewGuid().ToString("N"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _shareA.HandleAsync(stranger));

        var wrongKind = Answer("shareit.push", Guid.NewGuid().ToString("N"));
        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(wrongKind));

        var badId = new PeerEnvelope("short", ShareItFeature.OfferKind, _idA.Id, "Alice", DateTime.UtcNow,
            JsonSerializer.SerializeToElement(new { moduleId = "notes", title = "x", data = "{}" }, PeerProtocol.JsonOptions));
        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(badId));
    }

    [Fact]
    public async Task An_offer_that_is_never_answered_expires_and_loses_its_pending_file()
    {
        var id = Guid.NewGuid().ToString("N");
        _storeB.AddReceived(new ReceivedShare
        {
            Id = id,
            PeerId = _idA.Id,
            PeerName = "Alice",
            Module = "installers",
            ModuleTitle = "Installers",
            Title = "setup.exe",
            FileName = "setup.exe",
            ReceivedUtc = DateTime.UtcNow - ShareItStore.PendingOfferLifetime - TimeSpan.FromMinutes(1),
        });
        var folder = _storeB.PendingFolderFor(id);
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "setup.exe"), "left over");

        var expired = Assert.Single(_storeB.Feed().Incoming);

        Assert.Equal(ShareDecision.Expired, expired.Decision);
        Assert.Equal("This offer was not answered in time.", expired.Error);
        Assert.False(Directory.Exists(folder));

        // A late answer must not add data that was already thrown away.
        await Assert.ThrowsAsync<InvalidOperationException>(() => _shareB.AcceptAsync(id));
        Assert.Empty(_notesB.Applied);
    }

    [Fact]
    public async Task A_share_that_cannot_be_captured_or_reaches_nobody_is_not_left_in_the_history()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _shareA.SendAsync("nobody", "notes", "n1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _shareA.SendAsync(_idB.Id, "notes", "gone"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _shareA.SendAsync(_idB.Id, "installers", FileAt("notes.txt", Encoding.UTF8.GetBytes("text"))));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _shareA.SendAsync(_idB.Id, "vault", "n1"));

        var feed = _storeA.Feed();
        Assert.Empty(feed.Outgoing);
        Assert.Empty(feed.Incoming);
    }

    [Fact]
    public async Task Answering_an_offer_from_a_member_this_pc_no_longer_sees_still_answers_locally()
    {
        // Offered by somebody that is not in this machine's member list, so the answer has nowhere to go.
        await _shareB.HandleAsync(Offer(new { moduleId = "notes", title = "From a stranger", data = """{"body":"x"}""" }));
        var offer = Assert.Single(_storeB.Pending());
        Assert.NotEqual(_idA.Id, offer.PeerId);

        var agreed = await _shareB.AcceptAsync(offer.Id);

        Assert.Equal(ShareDecision.Accepted, agreed.Decision);
        Assert.Single(_notesB.Applied);
    }

    [Fact]
    public async Task The_peer_listener_refuses_share_kinds_it_does_not_handle()
    {
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_portB}") };

        var wrongKind = new PeerEnvelope(Guid.NewGuid().ToString("N"), "shareit.push", _idA.Id, "Alice",
            DateTime.UtcNow, JsonSerializer.SerializeToElement(new { }, PeerProtocol.JsonOptions));
        var wrongKindResponse = await http.PostAsJsonAsync("/peer/envelope", wrongKind, PeerProtocol.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, wrongKindResponse.StatusCode);

        var otherFeature = new PeerEnvelope(Guid.NewGuid().ToString("N"), "chat.text", _idA.Id, "Alice",
            DateTime.UtcNow, JsonSerializer.SerializeToElement(new { text = "x" }, PeerProtocol.JsonOptions));
        var otherResponse = await http.PostAsJsonAsync("/peer/envelope", otherFeature, PeerProtocol.JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, otherResponse.StatusCode);

        Assert.Empty(_storeB.Feed().Incoming);
    }

    [Fact]
    public async Task A_change_to_a_shared_copy_reaches_its_owner_as_a_proposal()
    {
        // Bob changes his copy of Alice's note; the copy keeps the change while Alice decides.
        var proposal = await _shareB.ProposeEditAsync(_idA.Id, "notes", "n2");

        Assert.Equal(ShareProposalState.Pending, proposal.State);
        Assert.Null(proposal.Error);
        Assert.Equal("n1", proposal.SourceItemId);
        Assert.Contains("eggs", proposal.Data);

        var received = Assert.Single(_storeA.Proposals());
        Assert.Equal(proposal.Id, received.Id);
        Assert.Equal("Bob", received.PeerName);
        Assert.Equal("Shopping list (shared)", received.Title);
        Assert.Equal("n1", received.SourceItemId);
        Assert.Equal(ShareProposalState.Pending, received.State);

        // Nothing is written on either machine until Alice answers.
        Assert.Empty(_notesA.Restored);
        var sent = Assert.Single(_storeB.Feed().SentProposals);
        Assert.Equal(ShareProposalState.Pending, sent.State);
    }

    [Fact]
    public async Task Agreeing_a_proposal_writes_the_change_on_the_owners_pc()
    {
        var proposal = await _shareB.ProposeEditAsync(_idA.Id, "notes", "n2");

        var decided = await _shareA.DecideAsync(proposal.Id, approve: true);

        Assert.Equal(ShareProposalState.Approved, decided.State);
        var written = Assert.Single(_notesA.Restored);
        Assert.Equal("n1", written.ItemId);
        Assert.Contains("eggs", written.Json);

        // Alice's answer reaches Bob with her own copy of the item, so the change stands on his machine too.
        var sent = Assert.Single(_storeB.Feed().SentProposals);
        Assert.Equal(ShareProposalState.Approved, sent.State);
        Assert.Null(sent.Error);
        Assert.Equal("n2", Assert.Single(_notesB.Restored).ItemId);
    }

    [Fact]
    public async Task Refusing_a_proposal_sends_the_owners_copy_back_so_the_change_is_undone()
    {
        var proposal = await _shareB.ProposeEditAsync(_idA.Id, "notes", "n2");

        var decided = await _shareA.DecideAsync(proposal.Id, approve: false);

        Assert.Equal(ShareProposalState.Rejected, decided.State);
        // Alice's own note is left alone: refusing does not write the sharer's version over it.
        Assert.Empty(_notesA.Restored);

        var sent = Assert.Single(_storeB.Feed().SentProposals);
        Assert.Equal(ShareProposalState.Rejected, sent.State);
        // Bob's copy goes back to what Alice has, which undoes the change on his machine.
        Assert.Contains("milk", Assert.Single(_notesB.Restored).Json);
    }

    [Fact]
    public async Task Deciding_the_same_proposal_twice_is_refused()
    {
        var proposal = await _shareB.ProposeEditAsync(_idA.Id, "notes", "n2");
        await _shareA.DecideAsync(proposal.Id, approve: true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _shareA.DecideAsync(proposal.Id, approve: false));
        Assert.Single(_notesA.Restored);
    }

    [Fact]
    public async Task A_change_for_an_item_this_machine_owns_has_nobody_to_ask()
    {
        // n1 is Alice's own note: there is no other machine it came from.
        await Assert.ThrowsAsync<InvalidOperationException>(() => _shareB.ProposeEditAsync(_idA.Id, "notes", "n1"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _shareB.ProposeEditAsync("nobody", "notes", "n2"));
        Assert.Empty(_storeB.Feed().SentProposals);
        Assert.Empty(_storeA.Proposals());
    }

    [Fact]
    public async Task Changing_the_mode_of_a_shared_item_reaches_the_machine_that_agreed()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "notes", "n1", ShareMode.ReadOnly);
        await _shareB.AcceptAsync(sent.Id);
        Assert.Equal(ShareMode.ReadOnly, _storeB.FindReceived(sent.Id)!.Mode);
        Assert.Empty(_notesB.ModeChanges);

        var toggled = await _shareA.SetModeAsync(sent.Id, ShareMode.Editable);

        Assert.Equal(ShareMode.Editable, toggled.Mode);
        Assert.Equal(ShareMode.Editable, _storeA.FindOutgoing(sent.Id)!.Mode);
        // The copy Bob already agreed to is made his to change, and the row here says what he may do with it.
        Assert.Equal(ShareMode.Editable, _storeB.FindReceived(sent.Id)!.Mode);
        Assert.Equal(("n1", false), Assert.Single(_notesB.ModeChanges));

        // A share that was never sent from here has no row to change.
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _shareA.SetModeAsync("nobody", ShareMode.Editable));
    }

    [Fact]
    public async Task Changing_the_mode_of_an_offer_that_is_still_waiting_installs_with_the_new_mode()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "notes", "n1", ShareMode.ReadOnly);

        await _shareA.SetModeAsync(sent.Id, ShareMode.Editable);

        // Nothing is installed yet, so only the offer's own mode changes here.
        Assert.Equal(ShareMode.Editable, _storeB.FindReceived(sent.Id)!.Mode);
        Assert.Empty(_notesB.ModeChanges);

        await _shareB.AcceptAsync(sent.Id);

        Assert.Equal(ShareMode.Editable, Assert.Single(_notesB.Applied).Mode);
        Assert.Empty(_notesB.ModeChanges);
    }

    [Fact]
    public async Task A_second_toggle_wins_and_each_one_reaches_the_copy()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "notes", "n1", ShareMode.ReadOnly);
        await _shareB.AcceptAsync(sent.Id);

        await _shareA.SetModeAsync(sent.Id, ShareMode.Editable);
        await _shareA.SetModeAsync(sent.Id, ShareMode.ReadOnly);

        Assert.Equal(ShareMode.ReadOnly, _storeA.FindOutgoing(sent.Id)!.Mode);
        Assert.Equal(ShareMode.ReadOnly, _storeB.FindReceived(sent.Id)!.Mode);
        Assert.Equal(2, _notesB.ModeChanges.Count);
        Assert.Equal(("n1", true), _notesB.ModeChanges[^1]);
    }

    [Fact]
    public async Task A_mode_message_for_a_share_this_machine_never_received_is_passed_over()
    {
        await _shareB.HandleAsync(new PeerEnvelope(Guid.NewGuid().ToString("N"), ShareItFeature.ModeKind, "strangerpeer", "Stranger", DateTime.UtcNow,
            JsonSerializer.SerializeToElement(new { mode = "readonly" }, PeerProtocol.JsonOptions)));

        Assert.Empty(_storeB.Feed().Incoming);
        Assert.Empty(_notesB.ModeChanges);
    }

    [Fact]
    public async Task A_mode_message_from_a_stranger_cannot_unlock_the_copy()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "notes", "n1", ShareMode.ReadOnly);
        await _shareB.AcceptAsync(sent.Id);

        await Assert.ThrowsAsync<ArgumentException>(() => _shareB.HandleAsync(new PeerEnvelope(sent.Id, ShareItFeature.ModeKind, "strangerpeer", "Stranger", DateTime.UtcNow,
            JsonSerializer.SerializeToElement(new { mode = "editable" }, PeerProtocol.JsonOptions))));

        Assert.Equal(ShareMode.ReadOnly, _storeB.FindReceived(sent.Id)!.Mode);
        Assert.Empty(_notesB.ModeChanges);
    }

    [Fact]
    public async Task A_failed_mode_change_is_kept_and_a_clean_one_clears_it()
    {
        var sent = await _shareA.SendAsync(_idB.Id, "notes", "n1", ShareMode.ReadOnly);
        await _shareB.AcceptAsync(sent.Id);
        await _serverB.DisposeAsync();

        var toggled = await _shareA.SetModeAsync(sent.Id, ShareMode.Editable);

        Assert.Equal(ShareMode.Editable, toggled.Mode);
        Assert.NotNull(toggled.Error);

        // With the peer reachable again, the row never keeps a lie: a clean send clears the older failure.
        _serverB = new PeerServer(_idB, new[] { _shareB }, _portB, "127.0.0.1");
        Assert.Null(await _serverB.StartAsync());

        var retoggled = await _shareA.SetModeAsync(sent.Id, ShareMode.ReadOnly);

        Assert.Equal(ShareMode.ReadOnly, retoggled.Mode);
        Assert.Null(retoggled.Error);
    }

    // --- Helpers -------------------------------------------------------------------

    private static ShareModuleRegistry Modules(ShareItStore store, FakeNotesModule notes) =>
        new(new IShareModule[] { notes, new InstallerShareModule(store) });

    /// <summary>A file in this test's own folder, as the ShareIt page would be given its path.</summary>
    private string FileAt(string name, byte[] bytes)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private PeerEnvelope Offer(object payload) => new(
        Guid.NewGuid().ToString("N"), ShareItFeature.OfferKind, "strangerpeer", "Stranger", DateTime.UtcNow,
        JsonSerializer.SerializeToElement(payload, PeerProtocol.JsonOptions));

    private PeerEnvelope Answer(string kind, string id) => new(
        id, kind, _idA.Id, "Alice", DateTime.UtcNow,
        JsonSerializer.SerializeToElement(new { shareId = id }, PeerProtocol.JsonOptions));

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// Stands in for the notes module: the real one writes to this machine's own notes.json, and a test must not
    /// touch the notes the user has. Apply only records that it ran, which is what the agree step decides.
    /// n2 is a copy of Alice's n1, so a change to it is the kind a proposal carries back to her.
    /// </summary>
    private sealed class FakeNotesModule : IShareModule
    {
        public List<ReceivedShare> Applied { get; } = new();

        /// <summary>What a proposal wrote over an item, as (itemId, json), in the order it happened.</summary>
        public List<(string ItemId, string Json)> Restored { get; } = new();

        /// <summary>What a change of mode set on a copy, as (sourceItemId, readOnly), in the order it happened.</summary>
        public List<(string SourceItemId, bool ReadOnly)> ModeChanges { get; } = new();

        public string Id => "notes";
        public string Title => "Notes";
        public bool TakesPath => false;

        public IReadOnlyList<ShareItem> Items() => new[]
        {
            new ShareItem("n1", "Shopping list", "note"),
            new ShareItem("n2", "Shopping list (shared)", "note"),
        };

        public ShareCapture Capture(string itemId) => itemId switch
        {
            "n1" => new ShareCapture("Shopping list", "note", """{"title":"Shopping list","body":"milk"}""", null, null),
            "n2" => new ShareCapture("Shopping list (shared)", "note", """{"title":"Shopping list (shared)","body":"eggs"}""", null, null),
            _ => throw new InvalidOperationException("That note is gone."),
        };

        public string Apply(ReceivedShare share)
        {
            Applied.Add(share);
            return share.Title;
        }

        public string Restore(string itemId, string json)
        {
            if (itemId is not ("n1" or "n2")) throw new InvalidOperationException("That note is gone.");
            Restored.Add((itemId, json));
            return "Shopping list";
        }

        public string SharedSourceId(string itemId) => itemId == "n2" ? "n1" : string.Empty;

        public void SetSharedMode(string sourceItemId, bool readOnly) => ModeChanges.Add((sourceItemId, readOnly));
    }
}
