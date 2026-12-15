using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using SimDash.Input;
using SimDash.Mirror;
using SimDash.Web;

namespace SimDash.Tests;

/// <summary>
/// Emparejamiento: código de 6 cifras de un solo uso, que caduca y aguanta pocos intentos; tokens guardados solo como
/// hash y que sobreviven a reinicios; olvidar móviles; módulos por móvil.
/// </summary>
public class PairingTests
{
    private sealed class Clock
    {
        public DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public void Advance(TimeSpan t) => Now += t;
    }

    private static (DevicePairing Pairing, Clock Clock) Create(string? path = null)
    {
        var clock = new Clock();
        return (new DevicePairing(path, now: () => clock.Now), clock);
    }

    private static string CodeOf(DevicePairing p)
    {
        Assert.NotNull(p.RequestCode("test"));
        return p.CurrentCode!.Value.Code;
    }

    private static string Wrong(string code) => code == "000000" ? "000001" : "000000";

    [Fact]
    public void The_right_code_gives_a_long_random_token_once()
    {
        var (p, _) = Create();
        string code = CodeOf(p);
        Assert.Matches("^[0-9]{6}$", code);

        var ok = p.TryPair(code, "Android · Chrome");
        Assert.Equal(PairResult.Ok, ok.Result);
        Assert.True(ok.Token!.Length >= 40);
        Assert.True(p.IsPaired(ok.Token));
        Assert.False(p.IsPaired(ok.Token + "x"));
        Assert.False(p.IsPaired(null));
        Assert.False(p.IsPaired(""));

        // De un solo uso: el mismo código ya no sirve.
        Assert.Null(p.CurrentCode);
        Assert.Equal(PairResult.Expired, p.TryPair(code, "otro").Result);
        Assert.NotEqual(ok.Token, p.TryPair(CodeOf(p), "otro").Token);
    }

    [Fact]
    public void Asking_again_reuses_the_code_so_it_does_not_give_more_tries()
    {
        var (p, _) = Create();
        string code = CodeOf(p);
        Assert.Equal(code, CodeOf(p));
        Assert.Equal(PairResult.Wrong, p.TryPair(Wrong(code), "x").Result);
        Assert.Equal(code, CodeOf(p));
    }

    [Fact]
    public void The_code_expires()
    {
        var (p, clock) = Create();
        string code = CodeOf(p);
        clock.Advance(DevicePairing.CodeLifetime);
        Assert.Null(p.CurrentCode);
        Assert.Equal(PairResult.Expired, p.TryPair(code, "x").Result);
    }

    [Fact]
    public void A_code_is_burnt_after_a_few_wrong_tries()
    {
        var (p, _) = Create();
        string code = CodeOf(p);
        for (int i = 1; i < DevicePairing.MaxTriesPerCode; i++)
        {
            var r = p.TryPair(Wrong(code), "x");
            Assert.Equal(PairResult.Wrong, r.Result);
            Assert.Equal(DevicePairing.MaxTriesPerCode - i, r.Left);
        }
        Assert.Equal(PairResult.Expired, p.TryPair(Wrong(code), "x").Result);
        // Ni siquiera el bueno: hay que pedir otro.
        Assert.Equal(PairResult.Expired, p.TryPair(code, "x").Result);
    }

    [Fact]
    public void Too_many_failures_lock_pairing_for_a_while()
    {
        var (p, clock) = Create();
        PairResult last = PairResult.Ok;
        for (int i = 0; i < DevicePairing.MaxFailures; i++)
        {
            string code = CodeOf(p);
            last = p.TryPair(Wrong(code), "x").Result;
        }
        Assert.Equal(PairResult.Locked, last);
        Assert.Null(p.RequestCode("x"));
        Assert.Equal(PairResult.Locked, p.TryPair("123456", "x").Result);

        clock.Advance(DevicePairing.LockTime);
        string fresh = CodeOf(p);
        Assert.Equal(PairResult.Ok, p.TryPair(fresh, "x").Result);
    }

    [Fact]
    public void Tokens_survive_a_restart_and_only_their_hash_is_stored()
    {
        var dir = Directory.CreateTempSubdirectory("simdash-pair-");
        try
        {
            string path = Path.Combine(dir.FullName, "simdash-datos", "dispositivos.json");
            var (p, _) = Create(path);
            var r = p.TryPair(CodeOf(p), "iPhone · Safari");
            p.Dispose();

            string json = File.ReadAllText(path);
            Assert.DoesNotContain(r.Token!, json);
            Assert.Contains(DevicePairing.Hash(r.Token!), json);
            Assert.Contains("iPhone · Safari", json);

            using var again = new DevicePairing(path);
            Assert.True(again.IsPaired(r.Token));
            Assert.Equal(r.Device!.Id, Assert.Single(again.Devices).Id);

            Assert.Equal(1, again.Revoke(r.Device.Id));
            Assert.False(again.IsPaired(r.Token));
            using var third = new DevicePairing(path);
            Assert.Empty(third.Devices);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Forgetting_all_forgets_every_phone_and_unknown_ids_do_nothing()
    {
        var (p, _) = Create();
        var a = p.TryPair(CodeOf(p), "a").Token;
        var b = p.TryPair(CodeOf(p), "b").Token;
        Assert.Equal(0, p.Revoke("nope"));
        Assert.Equal(2, p.Revoke("todos"));
        Assert.False(p.IsPaired(a));
        Assert.False(p.IsPaired(b));
    }

    [Fact]
    public void With_pairing_turned_off_everyone_may_act()
    {
        var p = new DevicePairing(null, enabled: false);
        Assert.True(p.IsPaired(null));
        Assert.True(p.Allows(null, "botonera"));
    }

    [Fact]
    public void A_broken_devices_file_pairs_nobody_instead_of_crashing()
    {
        var dir = Directory.CreateTempSubdirectory("simdash-pair-");
        try
        {
            string path = Path.Combine(dir.FullName, "dispositivos.json");
            File.WriteAllText(path, "{ esto no es json");
            using var p = new DevicePairing(path);
            Assert.Empty(p.Devices);
            Assert.False(p.IsPaired("loquesea"));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Each_phone_can_turn_its_own_modules_off_and_one_always_stays_on()
    {
        var (p, _) = Create();
        var a = p.TryPair(CodeOf(p), "a").Token;
        var b = p.TryPair(CodeOf(p), "b").Token;

        Assert.True(p.SetDisabledModules(a, ["retrovisor", "inventado"]));
        Assert.Equal(new[] { "retrovisor" }, p.DisabledModules(a).ToArray());
        Assert.False(p.Allows(a, "retrovisor"));
        Assert.True(p.Allows(a, "botonera"));
        Assert.True(p.Allows(b, "retrovisor")); // el otro móvil, a lo suyo
        Assert.False(p.SetDisabledModules(a, ["retrovisor"])); // sin cambios

        Assert.True(p.SetDisabledModules(a, DevicePairing.Modules));
        Assert.DoesNotContain("conduccion", p.DisabledModules(a));
        Assert.Equal(DevicePairing.Modules.Length - 1, p.DisabledModules(a).Count);

        Assert.False(p.SetDisabledModules(null, ["botonera"])); // sin emparejar no hay módulos
        Assert.False(p.SetDisabledModules("token-falso", ["botonera"]));
        Assert.False(p.Allows(null, "conduccion"));
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36", "Android · Chrome")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1", "iPhone · Safari")]
    [InlineData("Mozilla/5.0 (Linux; Android 14; SM-S911B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/26.0 Chrome/122.0 Mobile Safari/537.36", "Android · Samsung Internet")]
    [InlineData(null, "?")]
    public void Phones_get_a_recognisable_name(string? ua, string name) => Assert.Equal(name, DevicePairing.DeviceName(ua));

    [Fact]
    public void Device_cli_lists_and_forgets()
    {
        var dir = Directory.CreateTempSubdirectory("simdash-pair-");
        try
        {
            string path = DeviceCli.DevicesPath(dir.FullName);
            string id;
            using (var p = new DevicePairing(path))
            {
                p.RequestCode("x");
                id = p.TryPair(p.CurrentCode!.Value.Code, "Android · Chrome").Device!.Id;
            }
            var output = new StringWriter();
            Assert.Equal(0, DeviceCli.TryRun(["--dispositivos"], dir.FullName, output));
            Assert.Contains(id, output.ToString());
            Assert.Equal(1, DeviceCli.TryRun(["--olvidar", "nadie"], dir.FullName, output));
            Assert.Equal(0, DeviceCli.TryRun(["--olvidar", id], dir.FullName, output));
            using var after = new DevicePairing(path);
            Assert.Empty(after.Devices);
            Assert.Null(DeviceCli.TryRun(["--demo"], dir.FullName, output));
            Assert.Null(DeviceCli.TryRun([], dir.FullName, output));
        }
        finally { dir.Delete(true); }
    }
}

public class PairingProtocolTests
{
    [Fact]
    public void Hello_and_modules_messages_are_read()
    {
        Assert.Equal("abc", PairingProtocol.ReadHello("""{"t":"hola","token":"abc"}"""u8));
        Assert.Equal("", PairingProtocol.ReadHello("""{"t":"hola"}"""u8));
        Assert.Null(PairingProtocol.ReadHello("""{"t":"a","token":"abc"}"""u8));
        Assert.Null(PairingProtocol.ReadHello("basura"u8));
        Assert.Equal(new List<string> { "retrovisor", "obs" }, PairingProtocol.ReadModules("""{"t":"modulos","off":["retrovisor",3,"obs"]}"""u8));
        Assert.Equal(new List<string>(), PairingProtocol.ReadModules("""{"t":"modulos"}"""u8));
        Assert.Null(PairingProtocol.ReadModules("""{"t":"hola","off":[]}"""u8));
    }

    [Fact]
    public void Message_kinds_are_read_wherever_t_is()
    {
        Assert.Equal("tel", ClientHub.KindOf("""{"t":"tel","rpm":5000}"""u8));
        Assert.Equal("music", ClientHub.KindOf("""{"x":{"t":"no"},"t":"music"}"""u8));
        Assert.Null(ClientHub.KindOf("""[1,2]"""u8));
        Assert.Equal(new[] { "music", "obs", "obsres", "tel" },
            ClientHub.MutedKinds(new HashSet<string> { "conduccion", "musica", "obs", "botonera" }).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void Unpaired_phones_cannot_act_but_can_always_release_a_held_key()
    {
        var (actions, _) = ActionDef.FromConfig([new ActionConfig("claxon", "Claxon", "H", ActionMode.Hold)]);
        var svc = new ActionService(actions, new NullKeys(), null, 20, 60_000);
        int calls = 0;
        byte[]? Refuse(string type) { calls++; return ClientHub.Notice("no", "notPaired"); }

        var r = ClientHub.HandleMessage("""{"t":"a","id":"claxon","p":"down"}"""u8, 1, svc, gate: Refuse);
        Assert.Contains("notPaired", Encoding.UTF8.GetString(r!));
        foreach (var msg in new[] { """{"t":"m","cmd":"toggle"}""", """{"t":"obs","cmd":"grabar"}""", """{"t":"tema","cmd":"auto"}""", """{"t":"demo","cmd":"coche"}""" })
            Assert.Contains("notPaired", Encoding.UTF8.GetString(ClientHub.HandleMessage(Encoding.UTF8.GetBytes(msg), 1, svc, gate: Refuse)!));
        int before = calls;
        Assert.Null(ClientHub.HandleMessage("""{"t":"a","id":"claxon","p":"up"}"""u8, 1, svc, gate: Refuse));
        Assert.Equal(before, calls);
    }

    private sealed class NullKeys : IKeySender
    {
        public void Send(IReadOnlyList<KeyStroke> strokes) { }
    }
}

/// <summary>El hub de verdad, con WebSockets de verdad (por TCP local): lo que llega y lo que se rechaza.</summary>
public class PairingHubTests
{
    private sealed class Keys : IKeySender
    {
        public readonly List<string> Log = [];
        public void Send(IReadOnlyList<KeyStroke> strokes) { lock (Log) Log.AddRange(strokes.Select(s => s.Key.Name + (s.Up ? "↑" : "↓"))); }
    }

    private static async Task<(WebSocket Server, WebSocket Client)> SocketPairAsync()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        var server = await listener.AcceptTcpClientAsync();
        listener.Stop();
        return (WebSocket.CreateFromStream(server.GetStream(), true, null, TimeSpan.Zero),
                WebSocket.CreateFromStream(client.GetStream(), false, null, TimeSpan.Zero));
    }

    private static async Task SendAsync(WebSocket ws, string json) =>
        await ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, TestContext.Current.CancellationToken);

    /// <summary>Lee mensajes hasta uno de ese tipo (o null si no llega a tiempo).</summary>
    /// <remarks>Si no llega, el WebSocket queda abortado (así cancela .NET una lectura): solo al final de una prueba.</remarks>
    private static async Task<JsonElement?> WaitForAsync(WebSocket ws, string kind, Func<JsonElement, bool>? where = null, int ms = 2000, List<string>? seen = null)
    {
        using var cts = new CancellationTokenSource(ms);
        var buffer = new byte[16384];
        try
        {
            while (true)
            {
                var r = await ws.ReceiveAsync(buffer, cts.Token);
                var doc = JsonDocument.Parse(buffer.AsMemory(0, r.Count));
                seen?.Add(doc.RootElement.GetProperty("t").GetString()!);
                if (doc.RootElement.GetProperty("t").GetString() == kind && (where is null || where(doc.RootElement))) return doc.RootElement.Clone();
            }
        }
        catch (OperationCanceledException) { return null; }
    }

    [Fact]
    public async Task Only_paired_phones_press_keys_and_forgetting_one_stops_it_at_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var pairing = new DevicePairing(null);
        pairing.RequestCode("t");
        string token = pairing.TryPair(pairing.CurrentCode!.Value.Code, "x").Token!;
        var hub = new ClientHub { Pairing = pairing };
        var keys = new Keys();
        var (actions, _) = ActionDef.FromConfig([new ActionConfig("luces", "Luces", "L")]);
        await using var svc = new ActionService(actions, keys, null, 5, 60_000);
        var (server, client) = await SocketPairAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var run = hub.RunAsync(server, "test", svc, cts.Token);

        var first = await WaitForAsync(client, "acceso");
        Assert.False(first!.Value.GetProperty("emparejado").GetBoolean());
        Assert.True(first.Value.GetProperty("necesario").GetBoolean());

        await SendAsync(client, """{"t":"a","id":"luces","p":"tap"}""");
        var refused = await WaitForAsync(client, "aviso");
        Assert.Equal("notPaired", refused!.Value.GetProperty("code").GetString());

        // Telemetría sí, aun sin emparejar.
        hub.Broadcast("""{"t":"tel","rpm":1}"""u8.ToArray());
        Assert.NotNull(await WaitForAsync(client, "tel"));

        await SendAsync(client, $$"""{"t":"hola","token":"{{token}}"}""");
        Assert.NotNull(await WaitForAsync(client, "acceso", m => m.GetProperty("emparejado").GetBoolean()));
        await SendAsync(client, """{"t":"a","id":"luces","p":"tap"}""");
        await Task.Delay(150, ct);
        lock (keys.Log) Assert.Equal(["L↓", "L↑"], keys.Log);

        pairing.Revoke("todos");
        var forgotten = await WaitForAsync(client, "acceso", m => !m.GetProperty("emparejado").GetBoolean());
        Assert.NotNull(forgotten);
        await SendAsync(client, """{"t":"a","id":"luces","p":"tap"}""");
        Assert.Equal("notPaired", (await WaitForAsync(client, "aviso"))!.Value.GetProperty("code").GetString());

        cts.Cancel();
        try { await run; } catch (OperationCanceledException) { }
    }

    [Fact]
    public async Task The_pc_itself_does_not_need_to_pair()
    {
        var ct = TestContext.Current.CancellationToken;
        var hub = new ClientHub { Pairing = new DevicePairing(null) };
        var keys = new Keys();
        var (actions, _) = ActionDef.FromConfig([new ActionConfig("luces", "Luces", "L")]);
        await using var svc = new ActionService(actions, keys, null, 5, 60_000);
        var (server, client) = await SocketPairAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var run = hub.RunAsync(server, "127.0.0.1", svc, cts.Token, local: true);

        var first = await WaitForAsync(client, "acceso");
        Assert.True(first!.Value.GetProperty("emparejado").GetBoolean());
        Assert.False(first.Value.GetProperty("necesario").GetBoolean());
        await SendAsync(client, """{"t":"hola","token":""}""");
        await SendAsync(client, """{"t":"a","id":"luces","p":"tap"}""");
        await Task.Delay(150, ct);
        lock (keys.Log) Assert.Equal(["L↓", "L↑"], keys.Log);

        cts.Cancel();
        try { await run; } catch (OperationCanceledException) { }
    }

    [Fact]
    public async Task A_module_turned_off_on_a_phone_stops_reaching_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var pairing = new DevicePairing(null);
        pairing.RequestCode("t");
        string token = pairing.TryPair(pairing.CurrentCode!.Value.Code, "x").Token!;
        var hub = new ClientHub { Pairing = pairing };
        var (actions, _) = ActionDef.FromConfig([new ActionConfig("luces", "Luces", "L")]);
        await using var svc = new ActionService(actions, new Keys(), null, 5, 60_000);
        var (server, client) = await SocketPairAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var run = hub.RunAsync(server, "test", svc, cts.Token);

        await SendAsync(client, $$"""{"t":"hola","token":"{{token}}"}""");
        Assert.NotNull(await WaitForAsync(client, "acceso", m => m.GetProperty("emparejado").GetBoolean()));
        await SendAsync(client, """{"t":"modulos","off":["conduccion","botonera"]}""");
        var acc = await WaitForAsync(client, "acceso", m => m.GetProperty("modulosOff").GetArrayLength() == 2);
        Assert.NotNull(acc);

        // El "tel" sale antes que "music": si le llegara, se vería antes.
        hub.Broadcast("""{"t":"tel","rpm":1}"""u8.ToArray());
        hub.Broadcast("""{"t":"music","title":"x"}"""u8.ToArray());
        var seen = new List<string>();
        Assert.NotNull(await WaitForAsync(client, "music", seen: seen));
        Assert.DoesNotContain("tel", seen);

        await SendAsync(client, """{"t":"a","id":"luces","p":"tap"}""");
        Assert.Equal("moduleOff", (await WaitForAsync(client, "aviso"))!.Value.GetProperty("code").GetString());
        Assert.Equal(new[] { "botonera", "conduccion" }, pairing.DisabledModules(token).Order(StringComparer.Ordinal).ToArray());

        cts.Cancel();
        try { await run; } catch (OperationCanceledException) { }
    }

    [Fact]
    public void Each_phone_keeps_its_own_button_layout()
    {
        var dir = Directory.CreateTempSubdirectory("simdash-");
        try
        {
            var path = Path.Combine(dir.FullName, "dispositivos.json");
            var p = new DevicePairing(path);
            string? Pair(string name) { p.RequestCode("t"); return p.TryPair(p.CurrentCode!.Value.Code, name).Token; }
            var a = Pair("a");
            var b = Pair("b");
            int changes = 0;
            p.Changed += () => changes++;

            Assert.Null(p.Layout(a)); // sin elegir: el móvil usa el suyo
            Assert.True(p.SetLayout(a, "volante"));
            Assert.Equal("volante", p.Layout(a));
            Assert.Null(p.Layout(b)); // el otro, a lo suyo
            Assert.False(p.SetLayout(a, "volante")); // sin cambios
            Assert.False(p.SetLayout(a, "inventado"));
            Assert.False(p.SetLayout(a, null));
            Assert.Equal("volante", p.Layout(a));
            Assert.True(p.SetLayout(a, "clasico")); // elegido a propósito: también se guarda
            Assert.Equal("clasico", p.Layout(a));
            Assert.Equal(2, changes);

            Assert.False(p.SetLayout(null, "compacto")); // sin emparejar se lo guarda el móvil
            Assert.False(p.SetLayout("token-falso", "compacto"));
            Assert.Null(p.Layout(null));

            Assert.True(p.SetLayout(b, "zurdo"));
            p.Dispose();
            Assert.Contains("\"botonera\": \"zurdo\"", File.ReadAllText(path));
            using var again = new DevicePairing(path);
            Assert.Equal("zurdo", again.Layout(b));
            Assert.Equal("clasico", again.Layout(a));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Layout_messages_are_read_and_sent_only_when_there_is_one()
    {
        Assert.Equal("volante", PairingProtocol.ReadLayout("""{"t":"botonera","layout":"volante"}"""u8));
        Assert.Equal("", PairingProtocol.ReadLayout("""{"t":"botonera","layout":3}"""u8));
        Assert.Null(PairingProtocol.ReadLayout("""{"t":"modulos","layout":"volante"}"""u8));
        Assert.Null(PairingProtocol.ReadLayout("no json"u8));

        using var with = JsonDocument.Parse(PairingProtocol.Access(true, true, layout: "compacto"));
        Assert.Equal("compacto", with.RootElement.GetProperty("botonera").GetString());
        using var without = JsonDocument.Parse(PairingProtocol.Access(true, true));
        Assert.False(without.RootElement.TryGetProperty("botonera", out _));
    }

    [Fact]
    public async Task A_paired_phone_saves_its_layout_on_the_pc_and_an_unpaired_one_cannot()
    {
        var ct = TestContext.Current.CancellationToken;
        var pairing = new DevicePairing(null);
        pairing.RequestCode("t");
        string token = pairing.TryPair(pairing.CurrentCode!.Value.Code, "x").Token!;
        var hub = new ClientHub { Pairing = pairing };
        var (actions, _) = ActionDef.FromConfig([new ActionConfig("luces", "Luces", "L")]);
        await using var svc = new ActionService(actions, new Keys(), null, 5, 60_000);
        var (server, client) = await SocketPairAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var run = hub.RunAsync(server, "test", svc, cts.Token);

        // Sin emparejar: el PC no guarda nada y le dice que siga con el suyo (sin "botonera").
        await SendAsync(client, """{"t":"botonera","layout":"volante"}""");
        var refused = await WaitForAsync(client, "acceso", m => !m.GetProperty("emparejado").GetBoolean());
        Assert.False(refused!.Value.TryGetProperty("botonera", out _));
        Assert.Null(pairing.Layout(token));

        await SendAsync(client, $$"""{"t":"hola","token":"{{token}}"}""");
        var paired = await WaitForAsync(client, "acceso", m => m.GetProperty("emparejado").GetBoolean());
        Assert.False(paired!.Value.TryGetProperty("botonera", out _)); // aún no ha elegido
        await SendAsync(client, """{"t":"botonera","layout":"zurdo"}""");
        var saved = await WaitForAsync(client, "acceso", m => m.TryGetProperty("botonera", out var l) && l.GetString() == "zurdo");
        Assert.NotNull(saved);
        Assert.Equal("zurdo", pairing.Layout(token));

        // Uno que no existe: no cambia y se le recuerda el que tiene.
        await SendAsync(client, """{"t":"botonera","layout":"gigante"}""");
        Assert.NotNull(await WaitForAsync(client, "acceso", m => m.TryGetProperty("botonera", out var l) && l.GetString() == "zurdo"));
        Assert.Equal("zurdo", pairing.Layout(token));

        cts.Cancel();
        try { await run; } catch (OperationCanceledException) { }
    }
}

public class HostCheckTests
{
    private readonly HostCheck _check = new(["simdash.casa"], machineName: "SALON-PC", dnsSuffix: "fritz.box");

    [Theory]
    [InlineData("192.168.1.20:8080")]
    [InlineData("[fe80::1]:8080")]
    [InlineData("localhost:8080")]
    [InlineData("salon-pc:8080")]
    [InlineData("SALON-PC.local:8443")]
    [InlineData("salon-pc.fritz.box")]
    [InlineData("simdash.casa:8080")]
    public void This_pc_names_are_allowed(string host) => Assert.True(_check.IsAllowed(new HostString(host)));

    [Theory]
    [InlineData("evil.example:8080")]           // DNS rebinding: el nombre del atacante apuntando a este PC
    [InlineData("salon-pc.evil.example:8080")]
    [InlineData("localhost.evil.example")]
    [InlineData("")]
    public void Other_names_are_rejected(string host) => Assert.False(_check.IsAllowed(new HostString(host)));

    [Fact]
    public async Task The_middleware_answers_403_to_a_foreign_host()
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Host = new HostString("evil.example:8080");
        ctx.Response.Body = new MemoryStream();
        bool called = false;
        await _check.InvokeAsync(ctx, () => { called = true; return Task.CompletedTask; });
        Assert.False(called);
        Assert.Equal(403, ctx.Response.StatusCode);
    }
}

public class PairingEndpointTests
{
    private static HttpContext Ctx(string method, string? origin, string? contentType, IPAddress? remote = null)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = method;
        ctx.Request.Host = new HostString("192.168.1.20:8080");
        ctx.Request.Scheme = "http";
        if (origin is not null) ctx.Request.Headers.Origin = origin;
        if (contentType is not null) ctx.Request.ContentType = contentType;
        ctx.Connection.RemoteIpAddress = remote ?? IPAddress.Parse("192.168.1.34");
        return ctx;
    }

    [Fact]
    public void Own_page_posting_json_is_accepted() =>
        Assert.Null(PairingEndpoints.Reject(Ctx("POST", "http://192.168.1.20:8080", "application/json")));

    [Fact]
    public void Another_site_or_a_plain_form_is_rejected()
    {
        Assert.NotNull(PairingEndpoints.Reject(Ctx("POST", "https://evil.example", "application/json")));
        Assert.NotNull(PairingEndpoints.Reject(Ctx("POST", "http://192.168.1.20:8080", "application/x-www-form-urlencoded")));
        Assert.NotNull(PairingEndpoints.Reject(Ctx("POST", "http://192.168.1.20:8080", "text/plain")));
    }

    [Fact]
    public void Pc_only_endpoints_refuse_the_network()
    {
        Assert.NotNull(PairingEndpoints.Reject(Ctx("GET", null, null), localOnly: true));
        Assert.Null(PairingEndpoints.Reject(Ctx("GET", null, null, IPAddress.Loopback), localOnly: true));
        Assert.Null(PairingEndpoints.Reject(Ctx("GET", null, null, IPAddress.Loopback.MapToIPv6()), localOnly: true));
        Assert.Null(PairingEndpoints.Reject(Ctx("GET", null, null, IPAddress.IPv6Loopback), localOnly: true));
    }

    [Fact]
    public void The_qr_page_shows_the_code_only_on_the_pc()
    {
        Assert.Contains("/api/emparejar/pc", QrPage.Html("http://192.168.1.20:8080/", "<svg/>", "es", local: true));
        Assert.DoesNotContain("/api/emparejar", QrPage.Html("http://192.168.1.20:8080/", "<svg/>", "es"));
    }
}

/// <summary>El retrovisor solo captura con un juego abierto y alguien mirando.</summary>
public class MirrorGameTests
{
    private sealed class Source : IMirrorSource
    {
        public int Starts, Stops;
        public event Action<MirrorFrame>? FrameReady { add { } remove { } }
        public string? Status => "fake";
        public void Start(MirrorSettings s) => Starts++;
        public void Update(MirrorSettings s) { }
        public void Stop() => Stops++;
        public void Dispose() { }
    }

    private static MirrorService.Viewer Viewer() => new(WebSocket.CreateFromStream(new MemoryStream(), false, null, TimeSpan.Zero));

    [Fact]
    public void No_game_no_capture_and_closing_the_game_stops_it()
    {
        var src = new Source();
        var svc = new MirrorService(src, new SimDashConfig(), Path.Combine(Path.GetTempPath(), "no-se-usa.json"));

        int id = svc.AddViewer(Viewer());
        Assert.Equal(0, src.Starts);
        Assert.False(svc.Capturing);

        svc.SetGameRunning(true);
        Assert.Equal(1, src.Starts);
        Assert.True(svc.Capturing);

        svc.SetGameRunning(false);
        Assert.Equal(1, src.Stops);
        Assert.False(svc.Capturing);

        svc.SetGameRunning(true);
        svc.RemoveViewer(id);
        Assert.Equal(2, src.Stops);
        Assert.False(svc.Capturing);
    }

    [Fact]
    public void With_the_game_open_it_starts_when_someone_looks()
    {
        var src = new Source();
        var svc = new MirrorService(src, new SimDashConfig(), Path.Combine(Path.GetTempPath(), "no-se-usa.json"));
        svc.SetGameRunning(true);
        Assert.Equal(0, src.Starts);
        int a = svc.AddViewer(Viewer());
        int b = svc.AddViewer(Viewer());
        Assert.Equal(1, src.Starts);
        svc.RemoveViewer(a);
        Assert.Equal(0, src.Stops);
        svc.RemoveViewer(b);
        Assert.Equal(1, src.Stops);
    }

    [Fact]
    public void The_hub_tells_when_the_game_opens_or_closes_only_on_changes()
    {
        var hub = new ClientHub();
        var seen = new List<bool>();
        hub.GameRunningChanged += seen.Add;
        hub.SetGameRunning(false);
        hub.SetGameRunning(true);
        hub.SetGameRunning(true);
        hub.SetGameRunning(false);
        Assert.Equal([true, false], seen);
    }
}
