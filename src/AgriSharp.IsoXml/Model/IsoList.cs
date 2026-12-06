using System;
using System.Collections.ObjectModel;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A list of child elements. Adding an element sets its <see cref="IsoElement.Parent"/>; removing it
/// clears it. An element can be attached in only one place at a time: to move it, remove it first;
/// to copy it, use <see cref="IsoElement.DeepClone"/>.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
#pragma warning disable CA1710 // "IsoList" reads better than "IsoCollection".
public sealed class IsoList<T> : Collection<T>
#pragma warning restore CA1710
    where T : IsoElement
{
    private readonly IsoElement _owner;

    internal IsoList(IsoElement owner)
    {
        _owner = owner;
    }

    /// <summary>The element whose children the list holds.</summary>
    internal IsoElement Owner => _owner;

    /// <inheritdoc/>
    protected override void InsertItem(int index, T item)
    {
        Attach(item);
        base.InsertItem(index, item);
    }

    /// <inheritdoc/>
    protected override void SetItem(int index, T item)
    {
        var old = this[index];
        if (ReferenceEquals(old, item))
        {
            return;
        }

        Attach(item);
        base.SetItem(index, item);
        old.Parent = null;
    }

    /// <inheritdoc/>
    protected override void RemoveItem(int index)
    {
        this[index].Parent = null;
        base.RemoveItem(index);
    }

    /// <inheritdoc/>
    protected override void ClearItems()
    {
        foreach (var item in this)
        {
            item.Parent = null;
        }

        base.ClearItems();
    }

    private void Attach(T item)
    {
        Guard.NotNull(item);
        if (item.Parent is not null)
        {
            throw new InvalidOperationException(
                "The element is already attached to a parent. Remove it there first, or attach a copy made with DeepClone().");
        }

        item.Parent = _owner;
    }
}
