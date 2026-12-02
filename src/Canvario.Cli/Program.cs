using System.Text;

namespace Canvario.Cli;

/// <summary>Entry point of canvasctl; all the work is in <see cref="Cli"/> so it can be tested without a process.
/// WHY UTF-8 without a byte-order mark: plan and draw are read by Node and Python from our standard output, and the Windows console code page would turn every accented letter in a page into a wrong character.</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        return Cli.Run(args, Console.Out, Console.Error).GetAwaiter().GetResult();
    }
}
