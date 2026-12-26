using System.Text;
using System.Text.Json;

// Devuelve en JSON los argumentos recibidos, para comprobar que llegan intactos y por separado.
Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
switch (args.FirstOrDefault())
{
    case "fail":
        await Console.Error.WriteLineAsync("Error: fallo de prueba");
        return 1;
    case "hang":
        await Task.Delay(Timeout.InfiniteTimeSpan);
        return 0;
    case "read-stdin":
        Console.Write(await Console.In.ReadToEndAsync() is "" ? "stdin vacío" : "stdin con datos");
        return 0;
    case "echo-stdin":
        Console.InputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Write(await Console.In.ReadToEndAsync());
        return 0;
    case "progress":
        await Console.Error.WriteLineAsync("Refreshing album metadata.");
        await Console.Error.WriteLineAsync("Completed 1/2 selected copies.");
        return 0;
    default:
        Console.Write(JsonSerializer.Serialize(args));
        return 0;
}
