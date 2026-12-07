using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// Messages name an attribute by its C# name and the standard's code, e.g. <c>IsoTask.Status (TSK.G)</c>, and the
/// code alone for one the model does not define.
/// </summary>
public sealed class DiagnosticMessageTests
{
    private const string Root4 =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<LoadResult> Load(string body)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root4 + body + "</ISO11783_TaskData>"));
        return await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
    }

    private static string MessageOf(IsoXmlResult result, DiagnosticDescriptor descriptor) =>
        Assert.Single(result.Diagnostics, d => d.Descriptor == descriptor).Message;

    [Fact]
    public async Task A_value_that_cannot_be_read_names_the_attribute()
    {
        var loaded = await Load("""<PFD A="PFD1" C="North" D="abc"/>""");

        Assert.StartsWith("The value 'abc' of IsoPartfield.Area (PFD.D) is not a valid ", MessageOf(loaded, IsoXmlDiagnostics.InvalidAttributeValue), System.StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_undefined_value_names_the_attribute()
    {
        var loaded = await Load("""<TSK A="TSK1" G="9"/>""");

        Assert.Equal(
            "The value '9' of IsoTask.Status (TSK.G) is not defined by the standard; it is kept as is",
            MessageOf(loaded, IsoXmlDiagnostics.UndefinedEnumValue));
    }

    [Fact]
    public async Task A_missing_required_attribute_is_named()
    {
        var loaded = await Load("""<CTR A="CTR1"/>""");

        Assert.Equal("Required attribute IsoCustomer.LastName (CTR.B) has no value", MessageOf(loaded, IsoXmlDiagnostics.MissingRequiredAttribute));
    }

    [Fact]
    public async Task A_reference_to_an_element_without_an_id_names_the_attribute()
    {
        var set = (await Load("""<TSK A="TSK1" G="1"/>""")).TaskDataSet;
        var customer = new IsoCustomer { LastName = "Miller" };
        set.TaskData.Customers.Add(customer);
        set.TaskData.Tasks[0].Customer = customer;

        var saved = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        Assert.Equal(
            "IsoTask.Customer (TSK.C) references an element that has no ID",
            MessageOf(saved, IsoXmlDiagnostics.ReferenceTargetWithoutId));
    }

    [Fact]
    public async Task An_attribute_the_version_lacks_is_named()
    {
        var set = (await Load("""<CTP A="CTP1" B="Wheat" C="PGP1"/><PGP A="PGP1" B="Cereals"/>""")).TaskDataSet;
        set.TaskData.VersionMajor = IsoVersion.V3;

        var saved = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        Assert.Equal(
            "Attribute IsoCropType.ProductGroup (CTP.C) is not defined in ISOXML version 3 (introduced in version 4)",
            MessageOf(saved, IsoXmlDiagnostics.NotDefinedInVersion));
    }

    [Fact]
    public void An_attribute_the_model_does_not_define_is_named_by_its_code()
    {
        var task = new IsoTask();

        Assert.Equal(("IsoTask.Status (TSK.G)", "TSK.Z"), (task.AttributeName("G"), task.AttributeName("Z")));
    }
}
