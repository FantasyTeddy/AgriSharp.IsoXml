using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Samples;

/// <summary>
/// Saves a set as a zip file, loads it again, changes it and saves it as a folder: the usual round trip
/// between a farm management system and a terminal.
/// </summary>
public static class LoadAndSave
{
    public static async Task RunAsync(string workFolder, TextWriter output)
    {
        // A new set. Saving a path that ends in .zip writes a zip file, .xml a single XML file, any other path a folder.
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Sample FMIS";
        set.TaskData.ManagementSoftwareVersion = "1.0";
        set.TaskData.Customers.Add(new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller" });

        var zip = Path.Combine(workFolder, "TASKDATA.zip");
        await set.SaveAsync(zip, new SaveOptions { Overwrite = true });

        // Loading reports problems as diagnostics instead of throwing; set LoadOptions.Strict to throw on errors.
        // TimeLogs and other files stay in the zip and are read when needed; LoadOptions.Detach copies them into memory.
        var loaded = await TaskDataSet.LoadAsync(zip);
        foreach (var diagnostic in loaded.Diagnostics)
        {
            output.WriteLine(diagnostic);
        }

        var customer = loaded.TaskDataSet.TaskData.Customers.Single();
        customer.FirstName = "Anna";

        // The folder is the one that will contain TASKDATA.XML. The files are written under temporary names first, so a
        // failed save leaves the folder as it was.
        var folder = Path.Combine(workFolder, "TASKDATA");
        var saved = await loaded.TaskDataSet.SaveAsync(folder, new SaveOptions { Overwrite = true });

        output.WriteLine($"Saved {customer.FirstName} {customer.LastName} with {saved.Diagnostics.Count} diagnostics");
    }
}
