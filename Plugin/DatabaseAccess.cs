using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using FortniteEmotes.API;

namespace FortniteEmotes;

public partial class Plugin
{
    private const string AccessTable = "fortnite_emotes_access";

    private sealed record AccessCacheEntry(HashSet<string> Models, DateTime ExpiresAt);

    // Access state is owned by the game thread. The query only returns a detached set of names.
    private readonly Dictionary<ulong, AccessCacheEntry> _accessCache = new();
    private readonly Dictionary<ulong, object> _accessLoads = new();
    private string _databaseConnectionString = "";
    private volatile bool _databaseAvailable;
    private sealed class PendingAccessAction(CCSPlayerController player, Action action)
    {
        internal readonly CCSPlayerController Player = player;
        internal Action Action = action;
    }
    // Game-thread only. Repeated commands while the first query is pending replace the requested
    // action instead of queuing an unbounded burst of menus, props, chat and sound on completion.
    private readonly Dictionary<ulong, PendingAccessAction> _pendingAccessActions = new();

    private void InitializeDatabaseAccess()
    {
        var database = Config.Database;
        var builder = new MySqlConnectionStringBuilder
        {
            Server = database.Host,
            Port = database.Port,
            UserID = database.User,
            Password = database.Password,
            Database = database.DatabaseName,
            Pooling = true,
            ConnectionTimeout = 5,
            DefaultCommandTimeout = 5
        };

        _databaseConnectionString = builder.ConnectionString;
        _accessCache.Clear();
        _accessLoads.Clear();

        // Never touch the database on the game thread: a slow query stalls the tick and
        // can contribute to network backlogs and disconnects.
        Task.Run(() =>
        {
            try
            {
                using var connection = new MySqlConnection(_databaseConnectionString);
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = $"SELECT `model` FROM `{AccessTable}` LIMIT 0";
                command.ExecuteNonQuery();
                _databaseAvailable = true;
                Logger.LogInformation("Database access checks initialized using table {Table}.", AccessTable);

                if (!_pluginUnloading)
                    Server.NextWorldUpdate(() =>
                    {
                        if (!_pluginUnloading)
                            PrefetchAccessForConnectedPlayers();
                    });
            }
            catch (Exception exception)
            {
                _databaseAvailable = false;
                Logger.LogError(exception, "Database access checks are unavailable. Players will not be able to use purchased emotes or dances.");
            }
        });
    }

    private void PrefetchAccessForConnectedPlayers()
    {
        foreach (var player in Utilities.GetPlayers())
        {
            if (player.IsValid && !player.IsBot && !player.IsHLTV)
                LoadAccessAsync(player.SteamID);
        }
    }

    [GameEventHandler]
    public HookResult OnPlayerConnectFullAccess(EventPlayerConnectFull @event, GameEventInfo info)
    {
        var player = @event.Userid;
        if (player != null && player.IsValid && !player.IsBot && !player.IsHLTV)
            LoadAccessAsync(player.SteamID);

        return HookResult.Continue;
    }

    [GameEventHandler(HookMode.Pre)]
    public HookResult OnPlayerDisconnectAccess(EventPlayerDisconnect @event, GameEventInfo info)
    {
        if (@event.Userid is { IsValid: true } player)
        {
            ulong steamId = player.SteamID;
            _accessCache.Remove(steamId);
            _accessLoads.Remove(steamId);
            _pendingAccessActions.Remove(steamId);
            if (_activeBySteamId.TryGetValue(steamId, out var session) && session.Owns(player))
                StopActiveEmote(session);
            g_PlayerSettings.Remove(steamId);
            g_GloveSnapshots.Remove(steamId);
            playerWeapons.Remove(player.Slot);
            playerItems.Remove(player.Slot);
        }

        return HookResult.Continue;
    }

    private void LoadAccessAsync(ulong steamId)
    {
        if (_pluginUnloading || !_databaseAvailable || steamId == 0 || _accessLoads.ContainsKey(steamId))
            return;

        var load = new object();
        _accessLoads.Add(steamId, load);
        string connectionString = _databaseConnectionString;
        int lifetime = Math.Max(1, Config.Database.AccessCacheSeconds);

        _ = Task.Run(async () =>
        {
            HashSet<string>? models = null;
            try
            {
                var purchased = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                await using var connection = new MySqlConnection(connectionString);
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = $@"
                    SELECT `model`
                    FROM `{AccessTable}`
                    WHERE `steamid` = @steamid
                      AND (`expires` = 0 OR `expires` > UNIX_TIMESTAMP())";
                command.Parameters.AddWithValue("@steamid", steamId.ToString());

                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    if (!reader.IsDBNull(0))
                        purchased.Add(reader.GetString(0));
                }

                models = purchased;
            }
            catch (Exception exception)
            {
                Logger.LogError(exception, "Failed to load emote access for SteamID {SteamId}.", steamId);
            }

            var expiresAt = DateTime.UtcNow.AddSeconds(lifetime);
            if (!_pluginUnloading)
                Server.NextWorldUpdate(() => CompleteAccessLoad(steamId, load, models, expiresAt));
        });
    }

    private void CompleteAccessLoad(ulong steamId, object load, HashSet<string>? models, DateTime expiresAt)
    {
        if (_pluginUnloading || !_accessLoads.TryGetValue(steamId, out var current) || !ReferenceEquals(current, load))
            return;

        _accessLoads.Remove(steamId);
        models ??= _accessCache.GetValueOrDefault(steamId)?.Models ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _accessCache[steamId] = new AccessCacheEntry(models, expiresAt);

        if (_pendingAccessActions.Remove(steamId, out var pending) &&
            pending.Player.IsValidPlayer() && pending.Player.SteamID == steamId)
            pending.Action();
    }

    private void WithPlayerAccess(CCSPlayerController player, Action action)
    {
        if (_pluginUnloading)
            return;
        ulong steamId = player.SteamID;

        if (!_databaseAvailable || steamId == 0 || GetPurchasedModels(steamId) != null)
        {
            action();
            return;
        }

        // Repeated commands while the first query is pending replace the previous action.
        if (_pendingAccessActions.TryGetValue(steamId, out var pending) &&
            pending.Player.EntityHandle.Raw == player.EntityHandle.Raw)
            pending.Action = action;
        else
            _pendingAccessActions[steamId] = new PendingAccessAction(player, action);
    }

    private HashSet<string>? GetPurchasedModels(ulong steamId)
    {
        if (!_databaseAvailable || steamId == 0)
            return null;

        var cached = _accessCache.GetValueOrDefault(steamId);
        if (cached == null || cached.ExpiresAt <= DateTime.UtcNow)
            LoadAccessAsync(steamId);

        return cached?.Models;
    }

    private bool HasPurchasedAccess(ulong steamId, Emote emote) =>
        GetPurchasedModels(steamId)?.Contains(emote.Name) == true;

    private bool HasPurchasedAccess(CCSPlayerController player, Emote emote) =>
        HasPurchasedAccess(player.SteamID, emote);
}
