using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Tests;

internal static class TestModels
{
    public static IsoTaskData CustomerFarmTask()
    {
        var root = new IsoTaskData
        {
            VersionMajor = IsoVersion.V4,
            VersionMinor = 3,
            ManagementSoftwareManufacturer = "Test",
            ManagementSoftwareVersion = "1",
            DataTransferOrigin = IsoDataTransferOrigin.Fmis,
        };
        var customer = new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller" };
        var farm = new IsoFarm { Id = new IsoId("FRM", 1), Designator = "Hillside", Customer = customer };
        root.Customers.Add(customer);
        root.Farms.Add(farm);
        root.Tasks.Add(new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Planned, Customer = customer, Farm = farm });
        return root;
    }
}
