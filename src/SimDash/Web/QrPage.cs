using System.Net;

namespace SimDash.Web;

/// <summary>
/// Idiomas de la interfaz: inglés por defecto, y español, alemán y francés. La web del móvil elige sola
/// (web/i18n.js); esto es lo mismo para las pocas páginas que sirve el PC, a partir de Accept-Language.
/// </summary>
public static class UiLanguage
{
    public const string Fallback = "en";
    public static readonly string[] All = ["en", "es", "de", "fr"];

    /// <summary>"de-AT,de;q=0.9,en;q=0.5" → "de". El primero (por q) que sea uno de los cuatro; si no, inglés.</summary>
    public static string Pick(string? acceptLanguage)
    {
        if (string.IsNullOrWhiteSpace(acceptLanguage)) return Fallback;
        var ranked = new List<(string Lang, double Q, int Order)>();
        int order = 0;
        foreach (var part in acceptLanguage.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bits = part.Split(';', StringSplitOptions.TrimEntries);
            double q = 1;
            foreach (var b in bits.Skip(1))
            {
                if (b.StartsWith("q=", StringComparison.OrdinalIgnoreCase)
                    && double.TryParse(b[2..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) q = v;
            }
            var lang = bits[0].Split('-', '_')[0].ToLowerInvariant();
            if (q > 0 && All.Contains(lang)) ranked.Add((lang, q, order));
            order++;
        }
        return ranked.OrderByDescending(r => r.Q).ThenBy(r => r.Order).Select(r => r.Lang).FirstOrDefault() ?? Fallback;
    }
}

/// <summary>La página /qr del PC: el QR en grande para escanearlo con el móvil.</summary>
public static class QrPage
{
    private static string PairBox(PairTexts t)
    {
        string J(string v) => System.Text.Json.JsonSerializer.Serialize(v);
        return $$"""
            <div class="pair">
              <h2>{{WebUtility.HtmlEncode(t.Title)}}</h2>
              <div id="pc"><p>{{WebUtility.HtmlEncode(t.NoCode)}}</p></div>
              <h2>{{WebUtility.HtmlEncode(t.Devices)}}</h2>
              <ul id="pd"></ul>
            </div>
            <script>
            const T = { label: {{J(t.CodeLabel)}}, none: {{J(t.NoCode)}}, noDev: {{J(t.NoDevices)}}, forget: {{J(t.Forget)}}, confirm: {{J(t.Confirm)}}, exp: {{J(t.Expires)}} };
            const el = (tag, text, cls) => { const e = document.createElement(tag); if (text != null) e.textContent = text; if (cls) e.className = cls; return e; };
            async function tick() {
              let j;
              try { const r = await fetch('/api/emparejar/pc', { cache: 'no-store' }); if (!r.ok) return; j = await r.json(); } catch { return; }
              const pc = document.getElementById('pc');
              pc.replaceChildren(...(j.codigo
                ? [el('p', T.label), el('div', j.codigo.slice(0, 3) + ' ' + j.codigo.slice(3), 'code'), el('p', T.exp.replace('{s}', j.caduca))]
                : [el('p', T.none)]));
              const pd = document.getElementById('pd');
              const items = j.dispositivos.map((d) => {
                const li = el('li');
                const b = el('button', T.forget);
                b.onclick = async () => {
                  if (!confirm(T.confirm)) return;
                  await fetch('/api/emparejar/olvidar', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ id: d.id }) });
                  tick();
                };
                li.append(el('span', d.nombre), el('small', d.id + ' · ' + new Date(d.visto).toLocaleString()), b);
                return li;
              });
              pd.replaceChildren(...(items.length ? items : [el('li', T.noDev)]));
            }
            tick();
            setInterval(tick, 1500);
            </script>
            """;
    }

    private static readonly Dictionary<string, (string Scan, string Hint)> Texts = new()
    {
        ["en"] = ("Scan it with your phone or open", "Phone on the same Wi-Fi as this PC. Turn it sideways and tap once to go full screen."),
        ["es"] = ("Escanéalo con el móvil o abre", "El móvil en la misma Wi-Fi que este PC. Ponlo en horizontal y toca una vez para pantalla completa."),
        ["de"] = ("Mit dem Handy scannen oder öffnen:", "Handy im selben WLAN wie dieser PC. Quer halten und einmal tippen für Vollbild."),
        ["fr"] = ("Scanne-le avec ton téléphone ou ouvre", "Téléphone sur le même Wi-Fi que ce PC. Tourne-le à l’horizontale et touche une fois pour le plein écran."),
    };

    /// <summary>Textos del recuadro de emparejamiento (solo cuando la página se abre en el propio PC).</summary>
    private static readonly Dictionary<string, PairTexts> PairText = new()
    {
        ["en"] = new("Pair a phone", "Code to type on the phone", "No code right now. On the phone, tap Pair; the code shows up here.",
            "Paired phones", "None yet.", "Forget", "Forget this phone? It will have to pair again to use the buttons.", "expires in {s} s"),
        ["es"] = new("Emparejar un móvil", "Código para teclear en el móvil", "Ahora no hay código. En el móvil, toca Emparejar; el código sale aquí.",
            "Móviles emparejados", "Todavía ninguno.", "Olvidar", "¿Olvidar este móvil? Tendrá que emparejarse otra vez para usar los botones.", "caduca en {s} s"),
        ["de"] = new("Handy koppeln", "Code zum Eintippen auf dem Handy", "Gerade kein Code. Tippe auf dem Handy auf Koppeln; der Code erscheint hier.",
            "Gekoppelte Handys", "Noch keins.", "Entfernen", "Dieses Handy entfernen? Es muss sich neu koppeln, um die Tasten zu nutzen.", "läuft in {s} s ab"),
        ["fr"] = new("Appairer un téléphone", "Code à taper sur le téléphone", "Pas de code pour l’instant. Sur le téléphone, touche Appairer ; le code s’affiche ici.",
            "Téléphones appairés", "Aucun pour l’instant.", "Oublier", "Oublier ce téléphone ? Il devra s’appairer à nouveau pour utiliser les boutons.", "expire dans {s} s"),
    };

    private sealed record PairTexts(string Title, string CodeLabel, string NoCode, string Devices, string NoDevices, string Forget, string Confirm, string Expires);

    /// <param name="local">Abierta en el propio PC: enseña el código de emparejamiento vigente y los móviles emparejados.</param>
    public static string Html(string url, string svgQr, string? acceptLanguage, bool local = false)
    {
        var lang = UiLanguage.Pick(acceptLanguage);
        var (scan, hint) = Texts[lang];
        var u = WebUtility.HtmlEncode(url);
        string pairBox = local ? PairBox(PairText[lang]) : "";
        return $$"""
            <!doctype html><html lang="{{lang}}"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>simdash</title>
            <style>
            @font-face { font-family: S; font-weight: 1 1000; src: url(/fonts/sofia-sans-extra-condensed.woff2) format("woff2"); }
            @font-face { font-family: B; font-weight: 500; src: url(/fonts/barlow-condensed-500.woff2) format("woff2"); }
            html, body { margin: 0; height: 100%; background: #08090b; color: #eceef1; font: 500 22px B, system-ui, sans-serif; }
            body { display: grid; place-items: center; background: repeating-linear-gradient(-45deg, rgba(255,255,255,.018) 0 2px, transparent 2px 14px), #08090b; }
            .card { display: grid; grid-template-columns: auto 1fr; gap: 40px; align-items: center; padding: 40px 48px; max-width: 1000px;
              background: #0f1114; border: 1px solid #24272d; border-left: 4px solid #ff5f15;
              clip-path: polygon(24px 0, 100% 0, 100% calc(100% - 24px), calc(100% - 24px) 100%, 0 100%, 0 24px); }
            .qr { background: #fff; padding: 18px; width: 320px; clip-path: polygon(14px 0, 100% 0, 100% calc(100% - 14px), calc(100% - 14px) 100%, 0 100%, 0 14px); }
            .qr svg { display: block; width: 100%; height: auto; }
            h1 { margin: 0 0 8px; font: 800 64px/0.9 S, sans-serif; letter-spacing: .02em; text-transform: uppercase; }
            h1 span { color: #ff5f15; }
            p { margin: 0 0 10px; color: #8a9099; }
            .url { display: block; margin: 6px 0 22px; font: 800 44px/1 S, sans-serif; color: #eceef1; letter-spacing: .02em; word-break: break-all; }
            .bars { display: flex; gap: 4px; align-items: flex-end; height: 28px; margin-bottom: 18px; }
            .bars i { width: 14px; background: #eceef1; clip-path: polygon(0 30%, 100% 0, 100% 100%, 0 100%); }
            .bars i:nth-child(n+5) { background: #ff5f15; }
            body:has(.pair) { align-content: center; gap: 24px; }
            .pair { width: min(1000px, 92vw); box-sizing: border-box; padding: 24px 48px; background: #0f1114; border: 1px solid #24272d; font-size: 18px; }
            .pair h2 { margin: 0 0 12px; font: 800 30px/1 S, sans-serif; text-transform: uppercase; letter-spacing: .03em; }
            .pair .code { font: 800 72px/1 S, sans-serif; letter-spacing: .12em; color: #ff5f15; }
            .pair ul { list-style: none; margin: 8px 0 0; padding: 0; }
            .pair li { display: flex; gap: 16px; align-items: center; padding: 6px 0; border-top: 1px solid #24272d; }
            .pair li span { flex: 1; } .pair li small { color: #8a9099; }
            .pair button { font: inherit; color: #eceef1; background: #24272d; border: 0; padding: 6px 14px; cursor: pointer; }
            </style>
            <div class="card">
              <div class="qr">{{svgQr}}</div>
              <div>
                <div class="bars"><i style="height:40%"></i><i style="height:52%"></i><i style="height:64%"></i><i style="height:76%"></i><i style="height:88%"></i><i style="height:100%"></i></div>
                <h1>sim<span>dash</span></h1>
                <p>{{WebUtility.HtmlEncode(scan)}}</p>
                <b class="url">{{u}}</b>
                <p>{{WebUtility.HtmlEncode(hint)}}</p>
              </div>
            </div>
            {{pairBox}}
            </html>
            """;
    }
}
