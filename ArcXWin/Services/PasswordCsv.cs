using System.Text;

namespace ArcXWin.Services;

/// <summary>Reads the CSV that Chrome, Edge, Brave and Arc export from their password pages.</summary>
public static class PasswordCsv
{
    public static List<SavedLogin> Parse(string text)
    {
        var rows = Rows(text);
        var result = new List<SavedLogin>();
        if (rows.Count < 2) return result;
        var header = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Col(params string[] names) => header.FindIndex(h => names.Contains(h));
        int url = Col("url", "origin", "login_uri", "website"), user = Col("username", "login", "login_username", "user"), pass = Col("password", "login_password");
        if (url < 0 || pass < 0) return result;
        foreach (var r in rows.Skip(1))
        {
            string Get(int i) => i >= 0 && i < r.Count ? r[i] : "";
            var u = Get(url);
            if (!Uri.TryCreate(u, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) continue;
            if (Get(pass).Length == 0) continue;
            result.Add(new SavedLogin(uri.GetLeftPart(UriPartial.Authority), Get(user), Get(pass)));
        }
        return result;
    }

    private static List<List<string>> Rows(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = new List<string>();
            }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }
}
