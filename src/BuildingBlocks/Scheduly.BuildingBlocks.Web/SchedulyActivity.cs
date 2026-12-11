using System.Diagnostics;

namespace Scheduly.BuildingBlocks.Web;

public static class SchedulyActivity
{
    public const string Name = "Scheduly";

    public static readonly ActivitySource Source = new(Name);
}
