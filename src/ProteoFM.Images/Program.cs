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

        // Only a developer's computer has no container, and no image of a stranger either.
        if (!OperatingSystem.IsLinux())
        {
            await using var local = ImagesHost.Build(args);
            await local.RunAsync();
            return 0;
        }

        ContainerProcesses.Protect();
        var decoder = DecoderSettings.Default with { EndOthersAsync = EndOthersAsync };
        await using var app = ImagesHost.Build(args, decoder, new EndlessLifetime());
        await app.RunAsync();
        return 0;
    }

    private static async Task<bool> EndOthersAsync()
    {
        if (!await ContainerProcesses.EndOthersAsync())
        {
            // Nothing outlives process 1, and Docker starts the container again.
            await Console.Error.WriteLineAsync("Something of an image does not end, so the image service ends itself.");
            Environment.Exit(1);
        }

        return true;
    }
}
