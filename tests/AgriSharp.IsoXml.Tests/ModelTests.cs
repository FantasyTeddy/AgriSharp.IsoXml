using System;
using System.Linq;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Tests;

public class ModelTests
{
    [Fact]
    public void Adding_to_a_list_sets_parent_and_removing_clears_it()
    {
        var root = new IsoTaskData();
        var task = new IsoTask();

        root.Tasks.Add(task);
        Assert.Same(root, task.Parent);

        root.Tasks.Remove(task);
        Assert.Null(task.Parent);
    }

    [Fact]
    public void An_element_can_only_be_attached_once()
    {
        var first = new IsoTaskData();
        var second = new IsoTaskData();
        var task = new IsoTask();
        first.Tasks.Add(task);

        Assert.Throws<InvalidOperationException>(() => second.Tasks.Add(task));
        Assert.Throws<InvalidOperationException>(() => first.Tasks.Add(task));
    }

    [Fact]
    public void Replacing_a_list_item_detaches_the_old_one()
    {
        var root = new IsoTaskData();
        var old = new IsoTask();
        var replacement = new IsoTask();
        root.Tasks.Add(old);

        root.Tasks[0] = replacement;

        Assert.Null(old.Parent);
        Assert.Same(root, replacement.Parent);
    }

    [Fact]
    public void Id_must_match_the_element_type()
    {
        var task = new IsoTask();
        Assert.Throws<ArgumentException>(() => task.Id = new IsoId("CTR", 1));
    }

    [Fact]
    public void Implicit_conversion_creates_a_resolved_reference()
    {
        var customer = new IsoCustomer { Id = new IsoId("CTR", 5) };
        var task = new IsoTask { Customer = customer };

        Assert.True(task.Customer!.IsResolved);
        Assert.Same(customer, task.Customer.Target);
        Assert.Equal(new IsoId("CTR", 5), task.Customer.Id);

        IsoCustomer? none = null;
        task.Customer = none;
        Assert.Null(task.Customer);
    }

    [Fact]
    public void DeepClone_copies_the_subtree_and_redirects_internal_references()
    {
        var original = TestModels.CustomerFarmTask();

        var clone = original.DeepClone();

        Assert.Null(clone.Parent);
        var task = Assert.Single(clone.Tasks);
        Assert.NotSame(original.Tasks[0], task);
        Assert.Same(clone.Customers[0], task.Customer!.Target);
        Assert.Same(clone.Farms[0], task.Farm!.Target);
        Assert.Same(clone.Customers[0], clone.Farms[0].Customer!.Target);
        Assert.Equal(original.Tasks[0].Id, task.Id);
    }

    [Fact]
    public void DeepClone_of_a_single_element_keeps_external_references()
    {
        var original = TestModels.CustomerFarmTask();

        var task = original.Tasks[0].DeepClone();

        Assert.Null(task.Parent);
        Assert.Same(original.Customers[0], task.Customer!.Target);
    }

    [Fact]
    public void Every_element_with_a_designator_is_IIsoDesignated()
    {
        var elements = typeof(IsoElement).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(IsoElement)) && t.IsPublic).ToList();

        var withDesignator = elements.Where(t => t.GetProperty("Designator") is not null).OrderBy(t => t.Name).ToList();
        var designated = elements.Where(typeof(IIsoDesignated).IsAssignableFrom).OrderBy(t => t.Name).ToList();

        Assert.Equal(26, withDesignator.Count);
        Assert.Equal(withDesignator, designated);
    }

    [Fact]
    public void IIsoDesignated_names_elements_without_knowing_their_type()
    {
        static string? NameOf(IsoElement e) => e switch
        {
            IIsoDesignated { Designator: { } d } => d,
            IsoCustomer c => c.LastName,
            _ => null,
        };

        Assert.Equal("North", NameOf(new IsoFarm { Designator = "North" }));
        Assert.Equal("", NameOf(new IsoFarm()));
        Assert.Null(NameOf(new IsoTask()));
        Assert.Equal("Smith", NameOf(new IsoCustomer { LastName = "Smith" }));
    }

    [Fact]
    public void IsDescendantOf_follows_the_parent_chain_and_excludes_the_element_itself()
    {
        var root = new IsoTaskData();
        var device = new IsoDevice();
        var element = new IsoDeviceElement();
        var other = new IsoDevice();
        root.Devices.Add(device);
        root.Devices.Add(other);
        device.Elements.Add(element);

        Assert.True(element.IsDescendantOf(device));
        Assert.True(element.IsDescendantOf(root));
        Assert.True(device.IsDescendantOf(root));
        Assert.False(element.IsDescendantOf(element));
        Assert.False(element.IsDescendantOf(other));
        Assert.False(device.IsDescendantOf(element));
        Assert.False(root.IsDescendantOf(device));
        Assert.Throws<ArgumentNullException>(() => element.IsDescendantOf(null!));

        device.Elements.Remove(element);
        Assert.False(element.IsDescendantOf(device));
    }
}
