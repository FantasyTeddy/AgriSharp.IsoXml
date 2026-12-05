using System;
using System.IO;
using AgriSharp.IsoXml.Samples;

BuildModelInCode.Run(Console.Out);

var workFolder = Path.Combine(Path.GetTempPath(), "AgriSharp.IsoXml.Samples");
Directory.CreateDirectory(workFolder);
await LoadAndSave.RunAsync(workFolder, Console.Out);
await CustomSource.RunAsync(Console.Out);
await CustomTarget.RunAsync(Console.Out);
