// Headless play harness: hosts the real game server in-process and drives a bot player over
// the real game-server wire protocol (TCP, GameBitBuffer framing, production message classes).
using HeadlessPlay;

var options = Options.Parse(args);
if (options == null) return 2;

HostSetup.WriteRuntimeConfig(options);
try
{
    return Runner.Run(options);
}
finally
{
    HostSetup.CleanupRuntimeConfig(options);
}
