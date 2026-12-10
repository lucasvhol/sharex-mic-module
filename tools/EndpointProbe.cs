using System;
using System.Diagnostics;
using ShareXMic;

internal static class EndpointProbe
{
    [MTAThread]
    private static int Main(string[] args)
    {
        CaptureRole role = CaptureRole.Communications;
        if (args.Length < 1 || args.Length > 2 || (args[0] != "status" && args[0] != "toggle") ||
            (args.Length == 2 && !Enum.TryParse(args[1], true, out role)) ||
            (role != CaptureRole.Communications && role != CaptureRole.Multimedia))
        {
            Console.Error.WriteLine("Usage: EndpointProbe status|toggle [communications|multimedia]");
            return 2;
        }

        try
        {
            Stopwatch elapsed = Stopwatch.StartNew();
            using (var endpoint = new Endpoint(role))
            {
                bool muted = args[0] == "toggle" ? endpoint.Toggle() : endpoint.Muted;
                elapsed.Stop();
                Console.WriteLine("{0}: muted={1}; id={2}; hardware=0x{3:X}; operation_ms={4:F3}",
                    role, muted, endpoint.Id, endpoint.HardwareSupport, elapsed.Elapsed.TotalMilliseconds);
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("{0}: {1} (0x{2:X8})", role, error.Message, error.HResult);
            return 1;
        }
    }
}
