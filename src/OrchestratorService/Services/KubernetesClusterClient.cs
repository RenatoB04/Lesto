using System.Text.Json;
using k8s;
using k8s.Autorest;
using k8s.Models;
using OrchestratorService.Exceptions;
using OrchestratorService.Models;

namespace OrchestratorService.Services;

public sealed class KubernetesClusterClient(Func<IKubernetes> clientFactory, ILogger<KubernetesClusterClient> logger)
    : IClusterClient
{
    private const string NamespaceFile = "/var/run/secrets/kubernetes.io/serviceaccount/namespace";
    private const string OperationFailed = "The cluster operation failed";

    private readonly Lazy<IKubernetes> _client = new(clientFactory, LazyThreadSafetyMode.PublicationOnly);

    public Task<bool> ExistsAsync(string target, CancellationToken ct) =>
        GuardAsync(async () => await FindDeploymentAsync(target, ct) is not null, ct);

    public Task<ResourceSpec?> GetResourcesAsync(string target, CancellationToken ct) =>
        GuardAsync(async () =>
        {
            var deployment = await FindDeploymentAsync(target, ct);
            if (deployment is null) return null;

            var container = deployment.Spec?.Template?.Spec?.Containers?.FirstOrDefault(c => c.Name == target);
            var res = container?.Resources;
            return (ResourceSpec?)new ResourceSpec(
                Quantity(res?.Requests, "cpu"), Quantity(res?.Limits, "cpu"),
                Quantity(res?.Requests, "memory"), Quantity(res?.Limits, "memory"));
        }, ct);

    public Task<string> ScaleAsync(string target, int replicas, CancellationToken ct) =>
        GuardAsync(async () =>
        {
            var (ns, name) = await RequireDeploymentAsync(target, ct);
            var patch = new V1Patch($"{{\"spec\":{{\"replicas\":{replicas}}}}}", V1Patch.PatchType.MergePatch);
            await _client.Value.AppsV1.PatchNamespacedDeploymentScaleAsync(patch, name, ns, fieldManager: "lesto-orchestrator", cancellationToken: ct);
            return $"Deployment '{name}' scaled to {replicas} replicas";
        }, ct);

    public Task<string> SetResourcesAsync(string target, ResourceSpec changes, CancellationToken ct) =>
        GuardAsync(async () =>
        {
            var (ns, name) = await RequireDeploymentAsync(target, ct);

            var resources = new Dictionary<string, object>();
            var requests = Section(changes.CpuRequest, changes.MemoryRequest);
            var limits = Section(changes.CpuLimit, changes.MemoryLimit);
            if (requests.Count > 0) resources["requests"] = requests;
            if (limits.Count > 0) resources["limits"] = limits;

            var body = new
            {
                spec = new
                {
                    template = new
                    {
                        spec = new { containers = new[] { new { name = target, resources } } }
                    }
                }
            };
            var patch = new V1Patch(JsonSerializer.Serialize(body), V1Patch.PatchType.StrategicMergePatch);
            await _client.Value.AppsV1.PatchNamespacedDeploymentAsync(patch, name, ns, fieldManager: "lesto-orchestrator", cancellationToken: ct);
            return $"Deployment '{name}' resources updated (rolling update started)";
        }, ct);

    // Canonical form: the guardrails validated the value, the apiserver rejects lenient forms such as "500 m".
    private static Dictionary<string, string> Section(string? cpu, string? memory)
    {
        var d = new Dictionary<string, string>();
        if (cpu is not null) d["cpu"] = new ResourceQuantity(cpu).ToString();
        if (memory is not null) d["memory"] = new ResourceQuantity(memory).ToString();
        return d;
    }

    private static string? Quantity(IDictionary<string, ResourceQuantity>? map, string key) =>
        map is not null && map.TryGetValue(key, out var q) ? q.ToString() : null;

    private async Task<V1Deployment?> FindDeploymentAsync(string target, CancellationToken ct)
    {
        var ns = ResolveNamespace();
        var list = await _client.Value.AppsV1.ListNamespacedDeploymentAsync(
            ns, labelSelector: $"app.kubernetes.io/component={target}", cancellationToken: ct);
        return list.Items.FirstOrDefault();
    }

    private async Task<(string Namespace, string Name)> RequireDeploymentAsync(string target, CancellationToken ct)
    {
        var deployment = await FindDeploymentAsync(target, ct);
        var name = deployment?.Metadata?.Name;
        if (name is null)
        {
            logger.LogWarning("No deployment found for component {Target}", target);
            throw new DependencyUnavailableException(OperationFailed);
        }
        return (ResolveNamespace(), name);
    }

    private static string ResolveNamespace()
    {
        var ns = Environment.GetEnvironmentVariable("NAMESPACE");
        if (string.IsNullOrWhiteSpace(ns) && File.Exists(NamespaceFile))
            ns = File.ReadAllText(NamespaceFile);
        if (string.IsNullOrWhiteSpace(ns))
            throw new DependencyUnavailableException("Cluster namespace is not configured");
        return ns.Trim();
    }

    // No raw exception may escape: details go to the log only.
    private async Task<T> GuardAsync<T>(Func<Task<T>> operation, CancellationToken ct)
    {
        try
        {
            return await operation();
        }
        catch (DependencyUnavailableException)
        {
            throw;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpOperationException ex)
        {
            logger.LogError(ex, "Cluster call failed: status={Status} body={Body}",
                (int?)ex.Response?.StatusCode, ex.Response?.Content);
            throw new DependencyUnavailableException(OperationFailed);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Cluster call failed ({Type})", ex.GetType().Name);
            throw new DependencyUnavailableException(OperationFailed);
        }
    }
}
