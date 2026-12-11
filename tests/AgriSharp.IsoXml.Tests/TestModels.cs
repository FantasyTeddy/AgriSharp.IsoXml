using System;
using System.Collections.Generic;
using System.Reflection;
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

    /// <summary>Adds one element of each child kind, recursively, without repeating a type on its own path.</summary>
    public static void FillEveryChild(IsoElement element) => Fill(element, []);

    private static void Fill(IsoElement element, HashSet<Type> path)
    {
        path.Add(element.GetType());
        foreach (var property in element.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.PropertyType is not { IsGenericType: true } list || list.GetGenericTypeDefinition() != typeof(IsoList<>))
            {
                continue;
            }

            var childType = list.GetGenericArguments()[0];
            if (path.Contains(childType))
            {
                continue;
            }

            var child = (IsoElement)Activator.CreateInstance(childType)!;
            list.GetMethod("Add")!.Invoke(property.GetValue(element), [child]);
            Fill(child, path);
        }

        path.Remove(element.GetType());
    }
}
