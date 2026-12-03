using System.Globalization;
using System.Runtime.CompilerServices;

namespace UnderMyDesk.Core.Tests;

static class TestCulture
{
    // Formatting follows the current culture. Tests that don't name one get en-GB, whatever this machine uses.
    [ModuleInitializer]
    internal static void Pin()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
    }
}
