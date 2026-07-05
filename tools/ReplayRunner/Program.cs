using ReplayRunner;

if (args.Length != 1)
{
    Console.Error.WriteLine("사용법: dotnet run --project tools/ReplayRunner -- <replay.json>");
    return 1;
}

var replayPath = Path.GetFullPath(args[0]);
var service = new ReplayExecutionService();
var simLogPath = service.Run(replayPath);

Console.WriteLine($"Replay complete: {simLogPath}");
return 0;
