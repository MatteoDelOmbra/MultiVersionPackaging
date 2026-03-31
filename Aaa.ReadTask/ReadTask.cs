using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aaa.ReadTask;

public static class ReadTask
{
    public static void Run()
    {
        var factory = new NullLoggerFactory();
        var config = new MapperConfiguration(cfg => cfg.CreateMap<User, UserDto>(), factory);
        var mapper = config.CreateMapper();
        var users = GetUsers(new List<User>().AsQueryable(), config);
        Console.WriteLine("Run!");
    }

    private static List<UserDto> GetUsers(IQueryable<User> query, IConfigurationProvider config)
    {
        return query.ProjectTo<UserDto>(config).ToList();
    }

    // This attribute did not exist in v2.0
    [AutoMap(typeof(User))]
    public class UserDto
    {
        public string Name { get; set; }
    }

    private class User
    {
        public int Id { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Email { get; set; }
    }

    //This code would require polishing and would be copied into tasks that are using CommonLibrary
    public static void ExecuteLib()
    {
        var taskAssemblyPath = Path.Combine(AppContext.BaseDirectory, "Aaa.ReadTask.dll");
        var autoMapperPath = GetNuGetPackageFilePath(
            packageId: "AutoMapper",
            version: "16.0.0",
            "lib",
            "net8.0",
            "AutoMapper.dll");

        RunTaskInIsolatedContext(
            assemblyPath: taskAssemblyPath,
            dependencyAssemblyPaths: [autoMapperPath],
            typeName: "Aaa.ReadTask.ReadTask",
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