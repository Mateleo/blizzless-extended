// Headless play harness: hosts the real game server in-process and drives a bot player over
// the real game-server wire protocol (TCP, GameBitBuffer framing, production message classes).
// See README.md for usage. Nothing here touches the live server's database or ports.
using HeadlessPlay;

var options = Options.Parse(args);
if (options == null) return 2;

HostSetup.WriteRuntimeConfig(options);

return Runner.Run(options);
