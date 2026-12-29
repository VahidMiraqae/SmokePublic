using Smoke.AiGateway.Models;
using Smoke.AiGateway.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// Building the page from one snapshot: the counts shown as-is, and the rules that can take a
/// name away or move one to another slot (the socket limit, the remembered idle name, and the
/// cache a slot keeps).
/// </summary>
public sealed class GatewayViewTests
{
    private const string Now = "2026-12-14T14:05:00+00:00";

    private static string Done(string ip, string time, int queueMs = 0) =>
        $"2026-12-14T{time}+00:00 srvmachine haproxy[999]: {ip}:41000|192.0.2.10:4000|POST /v1/chat/completions HTTP/1.1|2026-12-14 14:04:52|1500/0/1/1499/1500|tot 1500 ms|st 200|queue {queueMs} ms";

    private static SlotDto Busy(int slot, string state, double tokS, double prompt = 0, double elapsed = 0) =>
        new() { Slot = slot, State = state, TokS = tokS, PromptTokens = prompt, ElapsedS = elapsed, Generated = 10 };

    private static SlotDto Idle(int slot, double heldTokens = 0) =>
        new() { Slot = slot, State = "idle", HeldTokens = heldTokens };

    private static Snapshot Snap(LiveDto? live, params string[] hap) =>
        new()
        {
            ServerNow = Now,
            Map = new List<string> { "192.0.2.41|alpha|x", "192.0.2.42|beta|x" },
            Conns = new List<string> { "1 192.0.2.41" },
            Hap = hap.ToList(),
            Metrics = new MetricsDto
            {
                Live = live,
                Totals = new TotalsDto { Requests = 42 },
            },
        };

    private static GatewayView Build(Snapshot s, GatewaySettings? cfg = null) =>
        new GatewayViewBuilder().Build(s, cfg ?? new GatewaySettings());

    [Fact]
    public void The_header_counts_the_engine_and_the_queue_in_front_of_it()
    {
        var view = Build(Snap(new LiveDto
        {
            State = "decoding",
            Phase = "decoding",
            Running = 2,
            Queued = 1,
            Waiting = 2,
            TokS = 80,
            Slots = new List<SlotDto> { Busy(0, "decoding", 50), Busy(1, "decoding", 30), Idle(2) },
        }));

        Assert.Equal(80, view.Header!.TokS);
        Assert.Equal(2, view.Header.Running);
        Assert.Equal(3, view.Header.Slots);
        Assert.Equal(3, view.Header.StrataQueue);
        Assert.Equal(42, view.Header.Requests);
        Assert.Equal(3, view.Slots.Count);
    }

    [Fact]
    public void The_slot_total_is_used_when_the_engine_does_not_report_one()
    {
        var view = Build(Snap(new LiveDto
        {
            Running = 2,
            TokS = 0,
            Slots = new List<SlotDto> { Busy(0, "decoding", 50), Busy(1, "decoding", 30) },
        }));

        Assert.Equal(80, view.Header!.TokS);
    }

    [Fact]
    public void One_client_cannot_hold_more_slots_than_it_has_sockets()
    {
        // Three slots started right after three requests from the same client, but that client
        // has a single socket open, so at most one of these can really be its turn.
        var view = Build(Snap(
            new LiveDto
            {
                Running = 3,
                Slots = new List<SlotDto>
                {
                    Busy(0, "decoding", 40, prompt: 100, elapsed: 5),
                    Busy(1, "decoding", 30, prompt: 100, elapsed: 10),
                    Busy(2, "decoding", 20, prompt: 100, elapsed: 15),
                },
            },
            Done("192.0.2.41", "14:04:54"), Done("192.0.2.41", "14:04:49"), Done("192.0.2.41", "14:04:44")));

        Assert.Equal("confident", view.Slots[0].Attrib!.Level);
        Assert.Equal("not", view.Slots[1].Attrib!.Level);
        Assert.Equal("not", view.Slots[2].Attrib!.Level);
        Assert.Contains("1 open socket", view.Slots[1].Attrib!.Note);
    }

    [Fact]
    public void The_cap_refuses_the_third_card_when_two_sockets_are_already_busy()
    {
        // Three slots claim alpha, and she holds two sockets: the two strongest claims stay,
        // the third card is refused with the plural count.
        var s = Snap(new LiveDto
        {
            Running = 3,
            Slots = new List<SlotDto>
            {
                Busy(0, "decoding", 40, prompt: 100, elapsed: 1),
                Busy(1, "decoding", 30, prompt: 100, elapsed: 6),
                Busy(2, "decoding", 20, prompt: 100, elapsed: 11),
            },
        }, Done("192.0.2.41", "14:04:59"), Done("192.0.2.41", "14:04:54"), Done("192.0.2.41", "14:04:49"));
        s.Conns = new List<string> { "2 192.0.2.41" };

        var view = Build(s);

        Assert.Equal("confident", view.Slots[0].Attrib!.Level);
        Assert.Equal("confident", view.Slots[1].Attrib!.Level);
        Assert.Equal("not", view.Slots[2].Attrib!.Level);
        Assert.Contains("2 open sockets", view.Slots[2].Attrib!.Note);
    }

    [Fact]
    public void A_client_that_has_gone_away_loses_its_name_and_cannot_inherit_its_cache()
    {
        var builder = new GatewayViewBuilder();
        var cfg = new GatewaySettings();

        // alpha's turn on slot 0, then the slot goes idle still holding her cache.
        builder.Build(Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(0, "decoding", 40, prompt: 100, elapsed: 5) },
        }, Done("192.0.2.41", "14:04:54")), cfg);
        builder.Build(Snap(new LiveDto { Slots = new List<SlotDto> { Idle(0, 5000) } }), cfg);

        // alpha closes her laptop: no socket open. Her name must not stay on the idle card, and the
        // memory that would write it back into owners.json is dropped with it.
        var gone = Snap(new LiveDto { Slots = new List<SlotDto> { Idle(0, 5000) } });
        gone.Conns = new List<string>();
        var goneView = builder.Build(gone, cfg);
        Assert.Null(goneView.Slots[0].Attrib);
        Assert.Empty(builder.Owners);

        // And a new request that fits her old cache must not inherit her name either: with only
        // beta connected, the slot can only be named from evidence about beta.
        var next = Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(0, "decoding", 40, prompt: 4000, elapsed: 2) },
        });
        next.Conns = new List<string> { "1 192.0.2.42" };
        Assert.NotEqual("alpha", builder.Build(next, cfg).Slots[0].Attrib!.Name);
    }

    [Fact]
    public void Pruning_drops_only_the_client_that_left()
    {
        var builder = new GatewayViewBuilder();
        var cfg = new GatewaySettings();

        // Both clients have a turn running: alpha on slot 0, beta on slot 1.
        var first = Snap(new LiveDto
        {
            Running = 2,
            Slots = new List<SlotDto>
            {
                Busy(0, "decoding", 40, prompt: 100, elapsed: 5),
                Busy(1, "decoding", 30, prompt: 100, elapsed: 10),
            },
        }, Done("192.0.2.41", "14:04:54"), Done("192.0.2.42", "14:04:49"));
        first.Conns = new List<string> { "1 192.0.2.41", "1 192.0.2.42" };
        builder.Build(first, cfg);

        // Only beta stays connected: alpha's memory goes with her socket, beta's stays on his card.
        var s = Snap(new LiveDto { Slots = new List<SlotDto> { Idle(0, 5000), Idle(1, 5000) } });
        s.Conns = new List<string> { "1 192.0.2.42" };
        var view = builder.Build(s, cfg);

        Assert.Null(view.Slots[0].Attrib);
        Assert.Equal("beta", view.Slots[1].Attrib!.Name);
    }

    [Fact]
    public void A_busy_slot_keeps_the_name_when_one_socket_cannot_cover_the_memory_too()
    {
        var builder = new GatewayViewBuilder();
        var cfg = new GatewaySettings();

        // alpha's turn on slot 1, and the slot is remembered by her while it sits idle.
        builder.Build(Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(1, "decoding", 40, prompt: 100, elapsed: 5) },
        }, Done("192.0.2.41", "14:04:54")), cfg);
        builder.Build(Snap(new LiveDto { Slots = new List<SlotDto> { Idle(1, 5000) } }), cfg);

        // Her new turn now runs on slot 0, and she still holds a single socket: one card, one name.
        var view = builder.Build(Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(0, "decoding", 40, prompt: 100, elapsed: 1), Idle(1, 5000) },
        }, Done("192.0.2.41", "14:04:54")), cfg);

        Assert.Equal("confident", view.Slots[0].Attrib!.Level);
        Assert.Equal("alpha", view.Slots[0].Attrib!.Name);
        Assert.Null(view.Slots[1].Attrib);   // the memory steps aside for the live claim
    }

    [Fact]
    public void A_remembered_name_survives_while_a_socket_of_its_client_is_still_free()
    {
        var builder = new GatewayViewBuilder();
        var cfg = new GatewaySettings();

        builder.Build(Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(1, "decoding", 40, prompt: 100, elapsed: 5) },
        }, Done("192.0.2.41", "14:04:54")), cfg);
        builder.Build(Snap(new LiveDto { Slots = new List<SlotDto> { Idle(1, 5000) } }), cfg);

        // alpha now holds two sockets: one runs on slot 0, and the memory on slot 1 still stands.
        var s = Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(0, "decoding", 40, prompt: 100, elapsed: 1), Idle(1, 5000) },
        }, Done("192.0.2.41", "14:04:54"));
        s.Conns = new List<string> { "2 192.0.2.41" };

        var view = builder.Build(s, cfg);

        Assert.Equal("alpha", view.Slots[0].Attrib!.Name);
        Assert.Equal("alpha", view.Slots[1].Attrib!.Name);   // the free socket keeps the memory alive
    }

    [Fact]
    public void A_slot_that_reuses_its_own_cache_continues_the_same_client()
    {
        var builder = new GatewayViewBuilder();
        var cfg = new GatewaySettings();

        // First read: slot 0 is alpha's turn, so the page remembers her for that slot.
        var first = builder.Build(Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(0, "decoding", 40, prompt: 100, elapsed: 5) },
        }, Done("192.0.2.41", "14:04:54")), cfg);
        Assert.Equal("alpha", first.Slots[0].Attrib!.Name);

        // Then the slot goes idle still holding that turn's cache.
        builder.Build(Snap(new LiveDto { Slots = new List<SlotDto> { Idle(0, 5000) } }), cfg);

        // A new turn whose prompt fits the cached session is the same conversation, with no guesswork.
        var third = builder.Build(Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(0, "decoding", 40, prompt: 4000, elapsed: 2) },
        }), cfg);

        Assert.Equal("confident", third.Slots[0].Attrib!.Level);
        Assert.Equal("alpha", third.Slots[0].Attrib!.Name);
        Assert.Contains("cache this slot holds", third.Slots[0].Attrib!.Note);
    }

    [Fact]
    public void The_cache_of_a_slot_does_not_swallow_a_much_smaller_new_session()
    {
        var builder = new GatewayViewBuilder();
        var cfg = new GatewaySettings();

        // Slot 0 is alpha's, and it keeps 5000 tokens of her session cached while idle.
        builder.Build(Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(0, "decoding", 40, prompt: 100, elapsed: 5) },
        }, Done("192.0.2.41", "14:04:54")), cfg);
        builder.Build(Snap(new LiveDto { Slots = new List<SlotDto> { Idle(0, 5000) } }), cfg);

        // beta opens a new, far shorter conversation on that same slot. The cached 5000 tokens are more
        // than his 800-token prompt, so a one-sided comparison would call this alpha's session.
        var s = Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(0, "decoding", 30, prompt: 800, elapsed: 3) },
        }, Done("192.0.2.42", "14:04:56"));
        s.Conns = new List<string> { "1 192.0.2.41", "1 192.0.2.42" };

        var view = builder.Build(s, cfg);

        Assert.Equal("beta", view.Slots[0].Attrib!.Name);
        Assert.DoesNotContain("cache this slot holds", view.Slots[0].Attrib!.Note);
    }

    [Fact]
    public void A_running_slot_reports_the_cache_the_next_turn_continues()
    {
        var builder = new GatewayViewBuilder();
        var cfg = new GatewaySettings();

        // The engine reports the cache on the running row itself, without ever showing an idle row.
        var first = builder.Build(Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto>
            {
                new() { Slot = 0, State = "decoding", TokS = 40, PromptTokens = 4000, ElapsedS = 30, HeldTokens = 4000 },
            },
        }, Done("192.0.2.41", "14:04:54")), cfg);
        Assert.Equal("alpha", first.Slots[0].Attrib!.Name);

        // The next turn of that session, with no request ending near its start, is still recognised
        // from the cache the slot is holding.
        var next = builder.Build(Snap(new LiveDto
        {
            Running = 1,
            Slots = new List<SlotDto> { Busy(0, "decoding", 40, prompt: 4200, elapsed: 2) },
        }), cfg);

        Assert.Equal("confident", next.Slots[0].Attrib!.Level);
        Assert.Equal("alpha", next.Slots[0].Attrib!.Name);
        Assert.Contains("cache this slot holds", next.Slots[0].Attrib!.Note);
    }

    [Fact]
    public void A_request_outside_the_slot_table_still_gets_a_card()
    {
        var view = Build(Snap(new LiveDto
        {
            Running = 1,
            State = "decoding",
            TokS = 25,
            ElapsedS = 6,
            OutsideSlots = 3,
            Slots = new List<SlotDto> { Idle(0) },
        }));

        Assert.Equal(2, view.Slots.Count);
        Assert.Equal("outside the slot table", view.Slots[1].Title);
        Assert.True(view.Slots[1].Busy);
    }

    [Fact]
    public void A_backend_queues_on_its_BACKEND_row_while_the_SERVER_row_carries_the_capacity()
    {
        // The shape the admin socket really answers: the queue (qcur/qmax) is counted on the
        // BACKEND row and stays zero on the SERVER row, while the admitted maxconn is the
        // server's. Reading either side alone shows a lie.
        var s = Snap(new LiveDto { Slots = new List<SlotDto>() });
        s.Stat = string.Join('\n',
            "# pxname,svname,qcur,qmax,scur,slim",
            "lan,FRONTEND,0,0,4,512",
            "gateway_operator,litellm,0,0,1,64",
            "gateway_operator,BACKEND,0,1,1,52",
            "gateway_shared,litellm,0,0,3,4",
            "gateway_shared,BACKEND,2,9,3,52",
            "admin,FRONTEND,0,0,1,10");

        var view = Build(s);

        Assert.Equal(new[] { "gateway_operator", "gateway_shared" }, view.Queues.Select(q => q.Name));
        Assert.Equal(1, view.Queues[0].Running);
        Assert.Equal(64, view.Queues[0].Limit);
        Assert.Equal(0, view.Queues[0].Waiting);
        Assert.Equal(1, view.Queues[0].Deepest);   // only the BACKEND row ever saw the queue
        Assert.Equal(3, view.Queues[1].Running);
        Assert.Equal(4, view.Queues[1].Limit);     // the server's maxconn, not the backend's
        Assert.Equal(2, view.Queues[1].Waiting);
        Assert.Equal(9, view.Queues[1].Deepest);
    }

    [Fact]
    public void A_FRONTEND_row_named_like_a_gateway_makes_no_queue_row()
    {
        // haproxy answers a FRONTEND row for every proxy; it carries the frontend's own counters and
        // says nothing about the backend, so it must not appear as a queue of zeros.
        var s = Snap(new LiveDto { Slots = new List<SlotDto>() });
        s.Stat = string.Join('\n',
            "# pxname,svname,qcur,qmax,scur,slim",
            "gateway_http,FRONTEND,0,0,7,512",
            "gateway_shared,BACKEND,2,9,3,52");

        var view = Build(s);

        Assert.Equal(new[] { "gateway_shared" }, view.Queues.Select(q => q.Name));
    }

    [Fact]
    public void A_backend_with_no_SERVER_row_answers_from_its_BACKEND_row_alone()
    {
        var s = Snap(new LiveDto { Slots = new List<SlotDto>() });
        s.Stat = string.Join('\n',
            "# pxname,svname,qcur,qmax,scur,slim",
            "gateway_shared,BACKEND,2,9,3,52");

        var view = Build(s);

        Assert.Equal(3, view.Queues[0].Running);
        Assert.Equal(52, view.Queues[0].Limit);
        Assert.Equal(2, view.Queues[0].Waiting);
        Assert.Equal(9, view.Queues[0].Deepest);
    }

    [Fact]
    public void Several_SERVER_rows_add_up_into_the_one_row_of_their_backend()
    {
        var s = Snap(new LiveDto { Slots = new List<SlotDto>() });
        s.Stat = string.Join('\n',
            "# pxname,svname,qcur,qmax,scur,slim",
            "gateway_shared,litellm-a,0,0,3,4",
            "gateway_shared,litellm-b,0,0,2,6",
            "gateway_shared,BACKEND,5,9,5,64");

        var view = Build(s);

        Assert.Single(view.Queues);
        Assert.Equal(5, view.Queues[0].Running);   // both engines
        Assert.Equal(10, view.Queues[0].Limit);    // and both maxconns
        Assert.Equal(5, view.Queues[0].Waiting);   // the queue counted on the BACKEND row
        Assert.Equal(9, view.Queues[0].Deepest);
    }

    [Fact]
    public void Traffic_counts_only_the_minutes_inside_the_window()
    {
        var s = Snap(new LiveDto { Slots = new List<SlotDto>() });
        s.ClientsCsv = new List<string>
        {
            "minute,client,requests",
            "2026-12-14 14:03,192.0.2.41,1",
            "2026-12-14 14:02,192.0.2.41,1",
            "2026-12-14 13:59,192.0.2.42,1",
            "2026-12-14 13:10,192.0.2.41,1",
        };

        var view = Build(s, new GatewaySettings { TrafficMinutes = 5 });

        Assert.Equal("alpha", view.Traffic[0].Name);
        Assert.Equal(2, view.Traffic[0].Count);
        Assert.Equal("14:03", view.Traffic[0].LastAt);
        Assert.Single(view.Traffic);
    }

    [Fact]
    public void Requests_held_by_a_cap_are_counted_separately()
    {
        var view = Build(Snap(
            new LiveDto { Slots = new List<SlotDto>() },
            Done("192.0.2.41", "14:01:00", queueMs: 250),
            Done("192.0.2.41", "14:02:00"),
            Done("192.0.2.41", "14:03:00", queueMs: 1200)));

        Assert.Equal(3, view.Totals.RequestsToday);
        Assert.Equal(2, view.Totals.HeldByCap);
        Assert.Equal(1200, view.Totals.LongestHoldMs);
    }

    [Fact]
    public void Gpus_pass_through_from_the_snapshot()
    {
        var s = Snap(new LiveDto { Slots = new List<SlotDto>() });
        s.Gpus = new List<GpuDto>
        {
            new() { Index = 0, Name = "NVIDIA GeForce RTX 4090", UtilPct = 81, MemUsedMiB = 16682, MemTotalMiB = 24564, TempC = 64, PowerW = 227.6 },
            new() { Index = 1, Name = "NVIDIA GeForce RTX 4090", UtilPct = 0, MemUsedMiB = 18288, MemTotalMiB = 24564, TempC = 55, PowerW = 86.9 },
        };

        var view = Build(s);

        Assert.Equal(2, view.Gpus.Count);
        Assert.Equal(0, view.Gpus[0].Index);
        Assert.Equal("NVIDIA GeForce RTX 4090", view.Gpus[0].Name);
        Assert.Equal(81, view.Gpus[0].UtilPct);
        Assert.Equal(16682, view.Gpus[0].MemUsedMiB);
        Assert.Equal(24564, view.Gpus[0].MemTotalMiB);
        Assert.Equal(64, view.Gpus[0].TempC);
        Assert.Equal(86.9, view.Gpus[1].PowerW);
    }

    [Fact]
    public void A_snapshot_without_gpus_builds_an_empty_gpu_list()
    {
        // An older snapshot script answers without the field: the page hides the GPU rows.
        var view = Build(Snap(new LiveDto { Slots = new List<SlotDto>() }));
        Assert.Empty(view.Gpus);
    }

    [Fact]
    public void The_snapshot_json_carries_the_gpu_rows()
    {
        // The wire format the server script prints: camelCase keys, and a value the card does not
        // report arrives as null instead of a number.
        var json = """
            {"serverNow":"2026-12-14T14:05:00+00:00",
             "gpus":[{"index":0,"name":"NVIDIA GeForce RTX 4090","utilPct":81,"memUsedMiB":16682,"memTotalMiB":24564,"tempC":null,"powerW":227.6}]}
            """;
        var s = System.Text.Json.JsonSerializer.Deserialize<Snapshot>(json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(s);
        Assert.Single(s.Gpus);
        Assert.Equal(0, s.Gpus[0].Index);
        Assert.Equal("NVIDIA GeForce RTX 4090", s.Gpus[0].Name);
        Assert.Equal(81, s.Gpus[0].UtilPct);
        Assert.Null(s.Gpus[0].TempC);
        Assert.Equal(227.6, s.Gpus[0].PowerW);
    }

    [Fact]
    public void Cpu_passes_through_from_the_snapshot()
    {
        var s = Snap(new LiveDto { Slots = new List<SlotDto>() });
        s.Cpu = new CpuDto { UsagePct = 42.5 };

        Assert.Equal(42.5, Build(s).Cpu!.UsagePct);
    }

    [Fact]
    public void A_snapshot_without_cpu_builds_no_cpu_row()
    {
        // An older snapshot script answers without the field: the page hides the CPU row.
        Assert.Null(Build(Snap(new LiveDto { Slots = new List<SlotDto>() })).Cpu);
    }

    [Fact]
    public void The_snapshot_json_carries_the_cpu_reading()
    {
        // The wire format the server script prints: camelCase keys.
        var json = """
            {"serverNow":"2026-12-14T14:05:00+00:00",
             "cpu":{"usagePct":12.5}}
            """;
        var s = System.Text.Json.JsonSerializer.Deserialize<Snapshot>(json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(s);
        Assert.Equal(12.5, s.Cpu!.UsagePct);
    }

    [Fact]
    public void The_day_rides_the_snapshot_into_the_view()
    {
        var s = Snap(new LiveDto { Slots = new List<SlotDto>() });
        s.History = new List<DayBucketDto>
        {
            new() { T = "11:00", InFlight = 2, Gpu0Util = 40.5, Gpu1Util = 50.25 },
            new() { T = "   ", InFlight = 9, Gpu0Util = 0, Gpu1Util = 0 },  // no time: filtered out
            new() { T = "11:05", InFlight = 6, Gpu0Util = 46.2, Gpu1Util = 51.2 },
        };
        s.ClientsDay = new List<ClientDayDto> { new() { Ip = "192.168.1.41", Requests = 933 } };
        s.Map = new List<string> { "192.168.1.41|iman" };

        var view = Build(s);

        Assert.Equal(2, view.Today.Count);
        Assert.Equal("11:05", view.Today[1].At);
        Assert.Equal(6, view.Today[1].InFlight);
        Assert.Equal(46.2, view.Today[1].Gpu0Util);
        Assert.Single(view.ClientsDay);
        Assert.Equal("iman", view.ClientsDay[0].Name);
        Assert.Equal(933, view.ClientsDay[0].Requests);
    }

    [Fact]
    public void An_older_snapshot_without_the_day_builds_empty_lists()
    {
        // An older snapshot script answers without the fields: the page hides the chart and the
        // day's table instead of drawing nothing as if it were data.
        var view = Build(Snap(new LiveDto { Slots = new List<SlotDto>() }));

        Assert.Empty(view.Today);
        Assert.Empty(view.ClientsDay);
    }

    [Fact]
    public void The_snapshot_json_carries_the_day()
    {
        // The wire format the server script prints: camelCase keys.
        var json = """
            {"serverNow":"2026-12-29T12:05:00+03:30",
             "history":[{"t":"12:00","inFlight":6,"gpu0Util":46.2,"gpu1Util":51.2}],
             "clientsDay":[{"ip":"192.168.1.41","requests":933}]}
            """;
        var s = System.Text.Json.JsonSerializer.Deserialize<Snapshot>(json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(s);
        Assert.Single(s.History);
        Assert.Equal("12:00", s.History[0].T);
        Assert.Equal(6, s.History[0].InFlight);
        Assert.Equal(51.2, s.History[0].Gpu1Util);
        Assert.Single(s.ClientsDay);
        Assert.Equal("192.168.1.41", s.ClientsDay[0].Ip);
        Assert.Equal(933, s.ClientsDay[0].Requests);
    }

    [Fact]
    public void A_snapshot_without_the_engine_still_builds_an_empty_page()
    {
        var view = Build(Snap(null));

        Assert.Null(view.Header);
        Assert.Empty(view.Slots);
        Assert.Empty(view.Queues);
    }
}
