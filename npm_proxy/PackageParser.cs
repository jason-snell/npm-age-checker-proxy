using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace npm_proxy;

public record PackageRef(string Name, string? Version);

public static partial class PackageParser {
    [GeneratedRegex(@"^\/((?:@[^\/]+\/)?[^\/\-][^\/]*)(?:\/([^\/]+))?$")]
    private static partial Regex PackagePath();

    public static PackageRef? Extract(string urlPath) {
        if (urlPath.EndsWith(".tgz") || urlPath.Contains("/-/")) {
            return null;
        }

        var match = PackagePath().Match(urlPath);

        if (!match.Success) {
            return null;
        }

        var name = match.Groups[1].Value;
        var version = match.Groups[2].Success ? match.Groups[2].Value : null;

        if (version != null && version.StartsWith('-')) {
            return null;
        }

        return new PackageRef(name, version);
    }
}