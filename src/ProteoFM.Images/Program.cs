namespace ProteoFM.Images;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args is [ImageDecoder.ChildArgument, var task])
        {
            await using var input = Console.OpenStandardInput();
            await using var output = Console.OpenStandardOutput();
            return (int)ImageWork.Run(task, input, output);
        }

        await using var app = ImagesHost.Build(args);
        await app.RunAsync();
        return 0;
    }
}
