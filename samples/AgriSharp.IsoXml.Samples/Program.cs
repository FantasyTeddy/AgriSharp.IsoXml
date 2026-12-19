using System;
using System.IO;
using AgriSharp.IsoXml.Samples;

BuildModelInCode.Run(Console.Out);

var workFolder = Path.Combine(Path.GetTempPath(), "AgriSharp.IsoXml.Samples");
Directory.CreateDirectory(workFolder);
await LoadAndSave.RunAsync(workFolder, Console.Out);
await CustomSource.RunAsync(Console.Out);
await CustomTarget.RunAsync(Console.Out);
await ConvertVersion.RunAsync(Console.Out);
await ReadTimeLog.RunAsync(Console.Out);
await ReadGrid.RunAsync(Console.Out);
await BuildPrescription.RunAsync(Console.Out);
await DeviceTree.RunAsync(Console.Out);
