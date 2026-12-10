using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Network;

namespace ValleyFinder;

/// <summary>
/// Opens the farm being played to friends, using the game's own co-op. The farm is open for as long
/// as this game is running; going back to the title screen closes it.
/// </summary>
public static class Hosting
{
    /// <summary>One cabin for each friend; the game is made for up to eight players.</summary>
    public const int CabinLimit = 7;

    public static bool Open => Game1.IsServer && Game1.server != null;

    public static string Start()
    {
        if (Game1.IsClient) return "You're visiting someone else's farm.";
        if (Open) return null;
        Game1.options.enableServer = true;
        Game1.options.ipConnectionsEnabled = true;
        // before the server is made, because the Steam lobby takes its privacy from here:
        // nobody gets in without being given the code
        Game1.options.serverPrivacy = ServerPrivacy.InviteOnly;
        Game1.multiplayerMode = 2;
        // what the game's own start-server call does
        Game1.server = new GameServer();
        Game1.server.startServer();
        SetFriendsOnly(false);
        return null;
    }

    public static bool FriendsOnly => Game1.netWorldState.Value.ServerPrivacy == ServerPrivacy.FriendsOnly;

    public static void SetFriendsOnly(bool friends)
    {
        Game1.options.serverPrivacy = friends ? ServerPrivacy.FriendsOnly : ServerPrivacy.InviteOnly;
        Game1.server?.setPrivacy(Game1.options.serverPrivacy);
    }

    /// <summary>The code friends type on the Co-op screen. Takes a few seconds to arrive; null without Steam or GOG.</summary>
    public static string InviteCode => Open ? Game1.server.getInviteCode() : null;

    /// <summary>This PC's addresses on the home network, for friends in the same house.</summary>
    public static string LocalAddresses()
    {
        try
        {
            var found = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                .Select(a => a.ToString()).Distinct().ToList();
            return found.Count > 0 ? string.Join(", ", found) : "not on a network";
        }
        catch (NetworkInformationException) { return "couldn't read it"; }
    }

    public static IEnumerable<string> Players() => Game1.getOnlineFarmers().Select(f => string.IsNullOrWhiteSpace(f.Name) ? "(choosing a farmer)" : f.Name);

    public static int Cabins => Game1.getFarm().buildings.Count(b => b.isCabin);

    /// <summary>Put a free cabin on the first clear patch near the farmhouse. Returns why not, or null.</summary>
    public static string AddCabin()
    {
        if (Game1.IsClient) return "Only the farm's owner can do that.";
        if (Cabins >= CabinLimit) return "The farm has all the cabins it can take.";
        var farm = Game1.getFarm();
        var house = farm.GetMainFarmHouseEntry();
        var layer = farm.map.Layers[0];
        var spots = from x in Enumerable.Range(2, layer.LayerWidth - 8)
                    from y in Enumerable.Range(8, layer.LayerHeight - 14)
                    orderby Vector2.Distance(new Vector2(x, y), new Vector2(house.X, house.Y))
                    select new Vector2(x, y);
        foreach (var spot in spots)
            if (farm.buildStructure("Cabin", spot, Game1.player, out _, magicalConstruction: true))
                return null;
        return "There's no clear space big enough. Clear a patch of the farm and try again.";
    }
}
