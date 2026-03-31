using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
using AutoMapper;

namespace Aaa.WriteTask;

public static class WriteTask
{
    public static void Run()
    {
        // This method does not exist in v16.0

        Mapper.CreateMap<string, int>();
        Console.WriteLine("Run!");
    }

    //This code would require polishing and would be copied into tasks that are using CommonLibrary
    public static void ExecuteLib()
    {
        var writeTaskAssemblyPath = Path.Combine(AppContext.BaseDirectory, "Aaa.WriteTask.dll");
        var autoMapperV2Path = GetNuGetPackageFilePath(
            packageId: "AutoMapper",
            version: "2.0.0",
            "lib",
            "net40-client",
            "AutoMapper.dll");

        RunTaskInIsolatedContext(
            assemblyPath: writeTaskAssemblyPath,
            dependencyAssemblyPaths: [autoMapperV2Path],
            typeName: "Aaa.WriteTask.WriteTask",
            methodName: "Run");
    }

    static void RunTaskInIsolatedContext(
        string assemblyPath,
        IReadOnlyCollection<string> dependencyAssemblyPaths,
        string typeName,
        string methodName)
    {
        if (!File.Exists(assemblyPath))
        {
            throw new FileNotFoundException($"Could not find assembly '{assemblyPath}'.", assemblyPath);
        }

        var loadContext = new IsolatedAssemblyLoadContext(dependencyAssemblyPaths);

        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
            InvokeStaticMethod(assembly, typeName, methodName);
        }
        finally
        {
            loadContext.Unload();
        }
    }

    static void InvokeStaticMethod(Assembly assembly, string typeName, string methodName)
    {
        var type = assembly.GetType(typeName, throwOnError: true)
                   ?? throw new InvalidOperationException($"Type '{typeName}' was not found in assembly '{assembly.FullName}'.");

        var method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)
                     ?? throw new MissingMethodException(typeName, methodName);

        try
        {
            method.Invoke(obj: null, parameters: null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();

            throw;
        }
    }

    static string GetNuGetPackageFilePath(string packageId, string version, params string[] relativeSegments)
    {
        var packageRoot = Environment.GetEnvironmentVariable("NUGET_PACKAGES");

        if (string.IsNullOrWhiteSpace(packageRoot))
        {
            packageRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".nuget",
                "packages");
        }

        var pathSegments = new List<string>
        {
            packageRoot,
            packageId.ToLowerInvariant(),
            version
        };

        pathSegments.AddRange(relativeSegments);

        var filePath = Path.Combine(pathSegments.ToArray());

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException(
                $"Could not find '{packageId}' version '{version}' at '{filePath}'.",
                filePath);
        }

        return filePath;
    }

    sealed class IsolatedAssemblyLoadContext(IReadOnlyCollection<string> dependencyAssemblyPaths) : AssemblyLoadContext(isCollectible: true)
    {
        private readonly Dictionary<string, string> dependencyAssemblyPathsByName = dependencyAssemblyPaths
            .ToDictionary(
                path => AssemblyName.GetAssemblyName(path).Name
                        ?? throw new InvalidOperationException($"Could not read assembly name from '{path}'."),
                path => path,
                StringComparer.OrdinalIgnoreCase);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is not null && dependencyAssemblyPathsByName.TryGetValue(assemblyName.Name, out var assemblyPath))
            {
                return LoadFromAssemblyPath(assemblyPath);
            }

            return null;
        }
    }
}