# Samples

Short, self-contained examples of the library. Each one is also run by the tests, so they stay in step with the API.

| Sample | Shows |
|---|---|
| [BuildModelInCode.cs](BuildModelInCode.cs) | Building a model in code: a customer, a farm and a task that references both |
| [LoadAndSave.cs](LoadAndSave.cs) | Saving a set as a zip file, loading it, changing it and saving it as a folder |
| [CustomSource.cs](CustomSource.cs) | Loading from storage the library does not know, such as a cloud blob container, with `ITaskDataSource` |
| [CustomTarget.cs](CustomTarget.cs) | Saving into such storage with `ITaskDataTarget` |
| [ConvertVersion.cs](ConvertVersion.cs) | Converting a version 4 set to version 3, and what the conversion reports |
| [ReadTimeLog.cs](ReadTimeLog.cs) | Writing a TimeLog, reading it back, and showing each value as the device presents it |
| [ReadGrid.cs](ReadGrid.cs) | Creating a prescription map (a type 2 grid) and reading its rates with the area of each cell |
| [BuildPrescription.cs](BuildPrescription.cs) | A prescription for a field: free IDs, a value presentation, 10 m cells over the boundary, rates entered as presented |
| [DeviceTree.cs](DeviceTree.cs) | A device as the tree of its elements, with the process data of each |

Run them all from the repository root:

```shell
dotnet run --project samples/AgriSharp.IsoXml.Samples
```

`LoadAndSave` writes into a folder `AgriSharp.IsoXml.Samples` in the temporary folder; the other samples work in
memory.

The [guides](../../docs/README.md) explain each topic in more detail.
