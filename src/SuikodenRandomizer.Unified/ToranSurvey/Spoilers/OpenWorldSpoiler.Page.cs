using System.Linq;
using System.Net;
using System.Text;

namespace SuikodenRandomizer.AvatarPlugin;

internal class SpoilerPage
{
    private readonly StringBuilder _body = new();
    private readonly StringBuilder _navigation = new();
    private static string Escape(string text) => WebUtility.HtmlEncode(text);

    internal string Page(string game, string mode, string seed, string[] party, string[] metadata, string characters, string treasure)
    {
        var html = new StringBuilder(_body.Length + 10000);
        html.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
            .Append("<title>").Append(Escape(mode)).Append(" spoiler · ").Append(Escape(seed)).Append("</title>").Append(Style)
            .Append("</head><body id=\"top\"><header><div class=\"wrap\"><p class=\"kicker\">Stars of Destiny &nbsp; / &nbsp; ").Append(Escape(game)).Append(" · ").Append(Escape(mode)).Append("</p>")
            .Append("<h1>Seed <strong>").Append(Escape(seed)).Append("</strong></h1><p class=\"party\">")
            .Append(string.Join(" &nbsp;·&nbsp; ", party.Select(Escape))).Append("</p><p class=\"meta\">")
            .Append(string.Join(" &nbsp; / &nbsp; ", metadata.Select(Escape)).Replace("&#215;", "×")).Append("</p></div></header><div class=\"tools\"><div class=\"wrap\">")
            .Append("<nav aria-label=\"Jump to section\">").Append(_navigation).Append("</nav>")
            .Append("<div class=\"filters\"><input id=\"query\" type=\"search\" aria-label=\"Search all tables\" placeholder=\"Find a fighter, location, item or battle ID\">")
            .Append("<label><input id=\"changed\" type=\"checkbox\"> Changes only</label><output aria-live=\"polite\"></output>")
            .Append("<button id=\"clear\" type=\"button\">Reset</button></div></div></div><main class=\"wrap\">")
            .Append(_body).Append("<p id=\"empty\" hidden>No matching rows. Clear a filter to see more.</p>")
            .Append("<footer>Characters &nbsp;").Append(Escape(characters)).Append("<br>Treasure &nbsp;")
            .Append(Escape(treasure)).Append("</footer></main>").Append(Script).Append("</body></html>");
        return html.ToString();
    }

    internal void Start(string id, string title, string description, params string[] headings)
    {
        _navigation.Append("<a href=\"#").Append(id).Append("\">").Append(Escape(title)).Append("</a>");
        _body.Append("<section id=\"").Append(id).Append("\"><h2>").Append(Escape(title))
            .Append("</h2><p>").Append(Escape(description)).Append("</p><div class=\"scroll\"><table><thead><tr>");
        foreach (string heading in headings) _body.Append("<th scope=\"col\">").Append(Escape(heading)).Append("</th>");
        _body.Append("</tr></thead><tbody>");
    }

    internal void Row(bool changed, params string[] values)
    {
        _body.Append(changed ? "<tr class=\"changed\">" : "<tr>");
        foreach (string value in values)
            _body.Append("<td>").Append(Escape(value)).Append("</td>");
        _body.Append("</tr>");
    }

    internal void End() => _body.Append("</tbody></table></div></section>");

    private const string Style = """
        <style>
        :root {color-scheme:light;--navy:#142e3d;--ink:#1c3340;--green:#116555;--line:#d8dfdb;--paper:#f8f7f2}
        * {box-sizing:border-box}
        body {margin:0;background:var(--paper);color:var(--ink);font:15px/1.45 "Segoe UI",sans-serif}
        .wrap {width:min(1440px,94%);margin:auto}
        header {background:var(--navy);color:white;padding:30px 0 24px;border-top:5px solid #ca9a4e}
        p {margin:0 0 12px;color:#455d68}
        .kicker {font-size:12px;text-transform:uppercase;letter-spacing:.16em;color:#ebca8a;font-weight:650}
        h1,h2 {font:normal 32px/1.2 Georgia,serif;margin:0;overflow-wrap:anywhere}
        h1 {font-size:clamp(26px,3.4vw,46px);color:#d2e5e6}
        h1 strong {color:#fff;font-weight:normal}
        .party {font-size:19px;font-weight:600;color:#fff;margin:12px 0 4px}
        .meta {color:#c2d9dd;margin:0;font-size:14px}
        .tools {position:sticky;top:0;z-index:2;background:white;border-bottom:1px solid #c8d4ce}
        nav,.filters {display:flex;align-items:center;gap:16px}
        nav {overflow-x:auto;white-space:nowrap;padding:12px 0 9px}
        a {color:var(--green);font-weight:650;text-decoration:none}
        a:hover,a:focus {text-decoration:underline}
        .filters {padding-bottom:12px;flex-wrap:wrap;gap:10px 18px}
        input,button {font:inherit;accent-color:var(--green)}
        input[type=search] {padding:8px 12px;border:1px solid #aebfbc;border-radius:5px;width:min(440px,100%)}
        button {color:var(--green);background:white;border:1px solid #afc5c0;padding:5px 14px;border-radius:5px;cursor:pointer}
        output {margin-left:auto;color:#455d68;font-variant-numeric:tabular-nums}
        section {padding-top:32px;scroll-margin-top:106px}
        h2 {font-size:28px;margin-bottom:6px}
        .scroll {overflow-x:auto;border:1px solid var(--line);border-radius:6px;background:white}
        table {border-collapse:collapse;width:100%;font-size:14px;font-variant-numeric:tabular-nums}
        th,td {text-align:left;padding:9px 12px;vertical-align:top}
        th {background:#e2ebe7;font-weight:650;white-space:nowrap}
        td {white-space:pre-line;border-top:1px solid #e2e6e2;overflow-wrap:break-word}
        td:first-child {font-weight:600}
        tbody tr:nth-child(even) {background:#f7faf9}
        tr.changed td:first-child {color:var(--green);box-shadow:inset 3px 0 #359580}
        tbody tr:hover {background:#fff3d9}
        #foes td:last-child,#battles td:last-child,#bosses td:last-child,#drops td:last-child {font:12px/1.55 Consolas,monospace;overflow-wrap:anywhere}
        #starter-stats td:nth-child(n+3),#foes td:nth-child(n+3):not(:last-child) {white-space:nowrap}
        footer {padding:28px 0 40px;overflow-wrap:anywhere;font:12px/1.8 Consolas,monospace;color:#546b75}
        #empty {padding-top:32px}
        @media(max-width:720px) {
          .tools {position:static} section {scroll-margin-top:0} header {padding:20px 0}
          .party {font-size:16px} nav {font-size:14px} td,th {padding:8px}
        }
        @media print {
          @page {size:landscape;margin:10mm}
          .tools {display:none} section {padding-top:14px} body,header {background:white;padding:0}
          header *,h1 strong {color:black!important} h2,p {break-after:avoid} h1 {font-size:22px} h2 {font-size:18px}
          tr {break-inside:avoid} .scroll {overflow:visible;border:none} table,td,th,td:last-child {font-size:9pt!important}
          td,th {padding:4px;white-space:normal!important} thead {display:table-header-group}
        }
        </style>
        """;

    private const string Script = """
        <script>
        const query = document.getElementById('query');
        const changed = document.getElementById('changed');
        const tables = Array.from(document.querySelectorAll('section'), section => ({
          section,
          link: document.querySelector('nav a[href="#' + section.id + '"]'),
          rows: Array.from(section.querySelectorAll('tbody tr'), row => ({
            row, changed: row.classList.contains('changed'),
            text: (section.querySelector('h2').textContent + ' ' + Array.from(row.cells, c => c.textContent).join(' ')).toLowerCase()
          }))
        }));
        function filter() {
          const terms = query.value.trim().toLowerCase().split(/\s+/);
          let count = 0;
          for (const {section, link, rows} of tables) {
            let matches = 0;
            for (const entry of rows) {
              const match = (!changed.checked || entry.changed) && terms.every(t => entry.text.includes(t));
              entry.row.hidden = !match;
              if (match) matches++;
            }
            section.hidden = link.hidden = matches === 0;
            count += matches;
          }
          document.querySelector('output').textContent = count.toLocaleString() + (count === 1 ? ' row' : ' rows');
          document.getElementById('empty').hidden = count > 0;
        }
        query.addEventListener('input', filter);
        changed.addEventListener('change', filter);
        document.getElementById('clear').addEventListener('click', () => {
          query.value = '';
          changed.checked = false;
          filter();
          query.focus();
        });
        filter();
        </script>
        """;
}
