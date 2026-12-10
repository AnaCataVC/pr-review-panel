using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PrReviewPanel.Models;

namespace PrReviewPanel.Core;

public sealed record GhAccount(string Login, bool IsActive);

public sealed class GhException(string message) : Exception(message);

/// <summary>
/// Reads open PRs through the GitHub CLI. Runs as the configured account's token rather than the
/// active one, because the active gh account changes with whichever repo was last worked on.
/// </summary>
public sealed class GhClient
{
    private const string Query = """
        query($q: String!, $cursor: String) {
          search(query: $q, type: ISSUE, first: 25, after: $cursor) {
            pageInfo { hasNextPage endCursor }
            nodes {
              ... on PullRequest {
                number title url isDraft reviewDecision createdAt updatedAt
                repository { name }
                author { login __typename }
                labels(first: 10) { nodes { name } }
                reviewRequests(first: 20) { nodes { requestedReviewer { ... on User { login } ... on Team { name } } } }
                reviews(last: 50) { nodes { author { login __typename } state submittedAt } }
                commits(last: 1) { nodes { commit { committedDate statusCheckRollup { state } } } }
                comments(last: 40) { nodes { author { login __typename } createdAt } }
                reviewThreads(first: 60) { nodes { isResolved comments(last: 1) { nodes { author { login __typename } createdAt } } } }
                timelineItems(last: 10, itemTypes: [REVIEW_REQUESTED_EVENT]) {
                  nodes { ... on ReviewRequestedEvent { createdAt requestedReviewer { ... on User { login } } } }
                }
              }
            }
          }
        }
        """;

    private const int MaxPages = 8;

    public async Task<IReadOnlyList<PullRequest>> FetchOpenPrsAsync(string login, string org, CancellationToken ct)
    {
        var token = (await RunGhAsync(["auth", "token", "--user", login], null, ct)).Trim();
        if (token.Length == 0)
            throw new GhException($"gh no tiene sesión para {login}. Corre: gh auth login");

        var search = $"is:pr is:open involves:{login} archived:false" + (string.IsNullOrWhiteSpace(org) ? "" : $" org:{org.Trim()}");
        var result = new List<PullRequest>();
        string? cursor = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var args = new List<string> { "api", "graphql", "-f", "query=" + Query, "-f", "q=" + search };
            if (cursor is not null) { args.Add("-f"); args.Add("cursor=" + cursor); }
            var json = await RunGhAsync(args, token, ct);
            using var doc = JsonDocument.Parse(json);
            var s = doc.RootElement.GetProperty("data").GetProperty("search");
            foreach (var node in s.GetProperty("nodes").EnumerateArray())
            {
                if (node.TryGetProperty("number", out _))
                    result.Add(ParsePr(node, login));
            }
            var info = s.GetProperty("pageInfo");
            if (!info.GetProperty("hasNextPage").GetBoolean()) break;
            cursor = info.GetProperty("endCursor").GetString();
        }
        return result;
    }

    /// <summary>Login of gh's active account; only used to seed the settings on first run.</summary>
    public async Task<string> GetActiveLoginAsync(CancellationToken ct) =>
        (await RunGhAsync(["api", "user", "--jq", ".login"], null, ct)).Trim();

    /// <summary>Lists GitHub accounts authenticated in gh CLI by parsing `gh auth status`.</summary>
    public async Task<IReadOnlyList<GhAccount>> GetAuthenticatedAccountsAsync(CancellationToken ct)
    {
        var (code, stdout, stderr) = await RunGhRawAsync(["auth", "status"], null, ct);
        var accounts = ParseAuthStatus(stdout + "\n" + stderr);
        if (code != 0 && accounts.Count == 0)
        {
            var combined = (stderr + "\n" + stdout).Trim();
            if (combined.Contains("not logged into", StringComparison.OrdinalIgnoreCase))
                return [];
            throw new GhException(string.IsNullOrWhiteSpace(combined)
                ? $"gh auth status terminó con código {code}."
                : combined);
        }
        return accounts;
    }

    /// <summary>Verifies that gh CLI currently holds a non-empty token for the given account.</summary>
    public async Task<bool> HasValidTokenAsync(string login, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(login)) return false;
        var (code, stdout, _) = await RunGhRawAsync(["auth", "token", "--user", login.Trim()], null, ct);
        return code == 0 && !string.IsNullOrWhiteSpace(stdout);
    }

    internal static IReadOnlyList<GhAccount> ParseAuthStatus(string output)
    {
        var result = new List<GhAccount>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? currentLogin = null;
        var currentActive = false;

        void Flush()
        {
            if (currentLogin is not null && seen.Add(currentLogin))
                result.Add(new GhAccount(currentLogin, currentActive));
            currentLogin = null;
            currentActive = false;
        }

        foreach (var raw in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.Contains("Logged in to ", StringComparison.OrdinalIgnoreCase))
            {
                Flush();
                const string marker = "Logged in to github.com account ";
                var idx = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    var rest = line[(idx + marker.Length)..].Trim();
                    var end = rest.IndexOfAny([' ', '(']);
                    var login = (end >= 0 ? rest[..end] : rest).Trim();
                    if (login.Length > 0) currentLogin = login;
                }
                continue;
            }
            if (currentLogin is not null && line.Contains("Active account:", StringComparison.OrdinalIgnoreCase))
            {
                currentActive = line.EndsWith("true", StringComparison.OrdinalIgnoreCase);
            }
        }
        Flush();
        return result;
    }

    internal static PullRequest ParsePr(JsonElement n, string login)
    {
        DateTimeOffset? requestedAt = null;
        foreach (var e in Nodes(n, "timelineItems"))
        {
            // Keep the latest request addressed to me; team requests carry no user login.
            if (e.TryGetProperty("requestedReviewer", out var rr) && rr.ValueKind == JsonValueKind.Object
                && rr.TryGetProperty("login", out var l) && string.Equals(l.GetString(), login, StringComparison.OrdinalIgnoreCase))
                requestedAt = Date(e, "createdAt");
        }

        var pending = new List<string>();
        foreach (var r in Nodes(n, "reviewRequests"))
        {
            if (r.GetProperty("requestedReviewer") is { ValueKind: JsonValueKind.Object } who)
            {
                if (who.TryGetProperty("login", out var u)) pending.Add(u.GetString() ?? "");
                else if (who.TryGetProperty("name", out var t)) pending.Add("@" + t.GetString());
            }
        }

        var reviews = new List<Review>();
        foreach (var r in Nodes(n, "reviews"))
        {
            if (r.TryGetProperty("submittedAt", out var at) && at.ValueKind == JsonValueKind.String)
                reviews.Add(new Review(ActorOf(r), r.GetProperty("state").GetString() ?? "", at.GetDateTimeOffset()));
        }

        var comments = new List<Comment>();
        foreach (var c in Nodes(n, "comments"))
            comments.Add(new Comment(ActorOf(c), Date(c, "createdAt")));

        var threads = new List<ReviewThread>();
        foreach (var t in Nodes(n, "reviewThreads"))
        {
            Comment? last = null;
            foreach (var c in Nodes(t, "comments")) last = new Comment(ActorOf(c), Date(c, "createdAt"));
            threads.Add(new ReviewThread(t.GetProperty("isResolved").GetBoolean(), last));
        }

        DateTimeOffset? lastCommit = null;
        var ciStatus = CiStatus.None;
        foreach (var c in Nodes(n, "commits"))
        {
            var commit = c.GetProperty("commit");
            lastCommit = Date(commit, "committedDate");
            if (commit.TryGetProperty("statusCheckRollup", out var rollup)
                && rollup.ValueKind == JsonValueKind.Object
                && rollup.TryGetProperty("state", out var state)
                && state.ValueKind == JsonValueKind.String)
            {
                ciStatus = ParseCiStatus(state.GetString());
            }
        }

        var labels = new List<string>();
        foreach (var l in Nodes(n, "labels")) labels.Add(l.GetProperty("name").GetString() ?? "");

        string? reviewDecision = n.TryGetProperty("reviewDecision", out var rd) && rd.ValueKind == JsonValueKind.String
            ? rd.GetString()
            : null;

        return new PullRequest(
            n.GetProperty("repository").GetProperty("name").GetString() ?? "",
            n.GetProperty("number").GetInt32(),
            n.GetProperty("title").GetString() ?? "",
            n.GetProperty("url").GetString() ?? "",
            ActorOf(n),
            n.GetProperty("isDraft").GetBoolean(),
            Date(n, "createdAt"),
            Date(n, "updatedAt"),
            labels, pending, reviews, comments, threads, lastCommit, requestedAt, reviewDecision, ciStatus);
    }

    internal static CiStatus ParseCiStatus(string? state) => state switch
    {
        "SUCCESS" => CiStatus.Success,
        "FAILURE" or "ERROR" => CiStatus.Failure,
        "PENDING" or "EXPECTED" => CiStatus.Pending,
        _ => CiStatus.None,
    };

    private static IEnumerable<JsonElement> Nodes(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var conn) && conn.ValueKind == JsonValueKind.Object
            ? conn.GetProperty("nodes").EnumerateArray()
            : [];

    // A deleted GitHub account comes back as a null author ("ghost").
    private static Actor ActorOf(JsonElement e) =>
        e.TryGetProperty("author", out var a) && a.ValueKind == JsonValueKind.Object
            ? new Actor(a.GetProperty("login").GetString() ?? "", a.GetProperty("__typename").GetString() == "Bot")
            : new Actor("ghost", false);

    private static DateTimeOffset Date(JsonElement e, string name) => e.GetProperty(name).GetDateTimeOffset();

    private static async Task<string> RunGhAsync(IEnumerable<string> args, string? token, CancellationToken ct)
    {
        var (exitCode, stdout, stderr) = await RunGhRawAsync(args, token, ct);
        if (exitCode != 0)
            throw new GhException($"gh terminó con código {exitCode}: {stderr.Trim()}");
        return stdout;
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunGhRawAsync(IEnumerable<string> args, string? token, CancellationToken ct)
    {
        var psi = new ProcessStartInfo("gh")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (token is not null) psi.Environment["GH_TOKEN"] = token;

        Process p;
        try
        {
            p = Process.Start(psi) ?? throw new GhException("No se pudo iniciar gh.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new GhException("No se encontró gh en el PATH. Instala GitHub CLI.");
        }

        using (p)
        {
            var stdout = p.StandardOutput.ReadToEndAsync(ct);
            var stderr = p.StandardError.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            return (p.ExitCode, await stdout, await stderr);
        }
    }
}
