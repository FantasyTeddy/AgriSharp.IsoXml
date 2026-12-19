using System;
using System.Reflection;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>
    /// Returns an ID for a new element of type <typeparamref name="T"/> that nothing in the task data or the link list
    /// has or names; e.g. <c>new IsoTask { Id = set.NextId&lt;IsoTask&gt;(), … }</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The ID is one past the furthest number of that type code in the set: in the task data, including elements from
    /// external files, and in the link list, both the IDs of elements and the IDs that references name. An ID that a
    /// removed element had is therefore not given out again while the set names a higher one or still refers to it.
    /// IDs the set cannot see are not counted: those in an external file that could not be read, in TimeLog files, or
    /// in unknown content. Each call reads the whole set.
    /// </para>
    /// <para>
    /// The sign follows the set's <see cref="IsoTaskData.DataTransferOrigin"/>: negative numbers for a task controller
    /// (<see cref="IsoDataTransferOrigin.Mics"/>), otherwise positive, as <see cref="IsoId"/> describes. Both this
    /// split and taking the number after the furthest one, rather than a gap, are the library's choices.
    /// </para>
    /// <para>
    /// Nothing is reserved: until the element is added to the set, the next call returns the same ID.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">
    /// The type of the element, e.g. <see cref="IsoTask"/>; its element code is the type code.
    /// </typeparam>
    /// <returns>The ID.</returns>
    /// <exception cref="InvalidOperationException">
    /// The set already names the furthest number an ID of the type code can hold.
    /// </exception>
    public IsoId NextId<T>()
        where T : IsoElement, IIsoIdentifiable
    {
        var code = IdCode<T>.Code;
        var collector = new IdCollector(code);
        collector.Add(TaskData);
        if (LinkList is { } linkList)
        {
            collector.Add(linkList);
        }

        var negative = TaskData.DataTransferOrigin == IsoDataTransferOrigin.Mics;
        var furthest = negative ? collector.Lowest : collector.Highest;
        var next = negative ? furthest - 1 : furthest + 1;
        return next is >= IsoId.MinNumber and <= IsoId.MaxNumber
            ? new IsoId(code, next)
            : throw new InvalidOperationException(
                $"The set names {new IsoId(code, furthest)}, the furthest a {code} ID can hold.");
    }

    private static class IdCode<T>
        where T : IsoElement
    {
        public static readonly string Code = typeof(T).GetCustomAttribute<IsoElementAttribute>()!.Code;
    }

    /// <summary>Collects the highest positive and the lowest negative number of one type code.</summary>
    private sealed class IdCollector(string code) : IReferenceVisitor
    {
        public long Highest { get; private set; }

        public long Lowest { get; private set; }

        public void Add(IsoElement root)
        {
            Visit(root);
            foreach (var element in root.GetDescendantElements())
            {
                Visit(element);
            }
        }

        public Ref<T>? Visit<T>(IsoElement owner, string attribute, Ref<T>? reference)
            where T : IsoElement
        {
            Note(reference?.Id);
            return reference;
        }

        private void Visit(IsoElement element)
        {
            if (element is IIsoIdentifiable identifiable)
            {
                Note(identifiable.Id);
            }

            element.VisitReferences(this);
        }

        private void Note(IsoId? id)
        {
            if (id is { } value && string.Equals(value.TypeCode, code, StringComparison.Ordinal))
            {
                Highest = Math.Max(Highest, value.Number);
                Lowest = Math.Min(Lowest, value.Number);
            }
        }
    }
}
