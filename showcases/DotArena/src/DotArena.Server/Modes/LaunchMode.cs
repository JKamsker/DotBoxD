namespace DotArena.Server.Modes;

public enum LaunchMode
{
    Web,
    Headless,
    Smoke
}

/// <summary>Extracts the mode flag; every other argument goes to the ASP.NET configuration system.</summary>
public static class LaunchModes
{
    public static LaunchMode Parse(string[] args, out string[] remaining)
    {
        var mode = LaunchMode.Web;
        var rest = new List<string>(args.Length);
        foreach (var arg in args)
        {
            switch (arg)
            {
                case "--headless":
                    mode = LaunchMode.Headless;
                    break;
                case "--smoke":
                    mode = LaunchMode.Smoke;
                    break;
                default:
                    rest.Add(arg);
                    break;
            }
        }

        remaining = [.. rest];
        return mode;
    }
}
