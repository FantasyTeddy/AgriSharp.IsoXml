using System.IO;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Samples;

/// <summary>Builds a small task data model in code: a customer, a farm and a task that references both.</summary>
public static class BuildModelInCode
{
    public static IsoTaskData Run(TextWriter output)
    {
        var taskData = new IsoTaskData
        {
            VersionMajor = IsoVersion.V4,
            VersionMinor = 3,
            ManagementSoftwareManufacturer = "Sample FMIS",
            ManagementSoftwareVersion = "1.0",
            DataTransferOrigin = IsoDataTransferOrigin.Fmis,
        };

        var customer = new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller" };
        var farm = new IsoFarm { Id = new IsoId("FRM", 1), Designator = "Hillside Farm", Customer = customer };
        var task = new IsoTask
        {
            Id = new IsoId("TSK", 1),
            Designator = "Spring fertilizing",
            Status = IsoTaskStatus.Planned,
            Customer = customer,   // implicit conversion to Ref<IsoCustomer>
            Farm = farm,
        };

        taskData.Customers.Add(customer);
        taskData.Farms.Add(farm);
        taskData.Tasks.Add(task);

        // References hold the target object; Parent is maintained by the child lists.
        output.WriteLine($"{task.Designator}: customer {task.Customer?.Target?.LastName}, farm {task.Farm?.Target?.Designator}");
        output.WriteLine($"Task is attached to {(task.Parent == taskData ? "the root" : "something else")}");
        return taskData;
    }
}
