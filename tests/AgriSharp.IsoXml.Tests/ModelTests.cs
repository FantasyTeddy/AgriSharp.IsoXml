using System;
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
}
