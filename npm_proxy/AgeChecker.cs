using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace npm_proxy;

public record AgeCheckResult(bool Allowed, string Reason, double AgeDays = 0);

public static class AgeChecker {
    public static async Task<AgeCheckResult> Check(HttpClient client, string registry, string name, string? version, int minAgeDays) {
        try {
            var path = version != null
                ? $"{registry}/{Uri.EscapeDataString(name)}/{Uri.EscapeDataString(version)}"
                : $"{registry}/{Uri.EscapeDataString(name)}";

            using var response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead);

            if (!response.IsSuccessStatusCode) {
                return new AgeCheckResult(true, "upstream error, allowing");
            }

            using var stream = await response.Content.ReadAsStreamAsync();
            using var doc = await JsonDocument.ParseAsync(stream);

            var root = doc.RootElement;

            string? publishTime = null;

            if (version != null) {
                if (root.TryGetProperty("time", out var timeProp) && timeProp.TryGetProperty(version, out var versionTime)) {
                    publishTime = versionTime.GetString();
                }
                else if (root.TryGetProperty("_npmPublishTime", out var npmTime)) {
                    publishTime = npmTime.GetString();
                }
            }
            else {
                if (root.TryGetProperty("dist-tags", out var tags) && tags.TryGetProperty("latest", out var latestTag)) {
                    var latestVersion = latestTag.GetString();
                    if (latestVersion != null && root.TryGetProperty("time", out var timeProp) && timeProp.TryGetProperty(latestVersion, out var latestTime)) {
                        publishTime = latestTime.GetString();
                    }
                }
            }

            if (publishTime == null) {
                return new AgeCheckResult(true, "no publish time, allowing");
            }

            if (!DateTime.TryParse(publishTime, out var dt)) {
                return new AgeCheckResult(true, "invalid time format, allowing");
            }

            var age = (DateTime.UtcNow - dt.ToUniversalTime()).TotalDays;

            if (age < minAgeDays) {
                return new AgeCheckResult(
                    false,
                    $"\"{name}@{version ?? "latest"}\" is only {age:F1} days old (minimum: {minAgeDays} days)",
                    age
                );
            }

            return new AgeCheckResult(true, "ok", age);
        }
        catch (Exception ex) {
            Console.WriteLine($"[ERROR] Age check for {name}: {ex.Message}");
            return new AgeCheckResult(true, "exception, allowing");
        }
    }
}