# npm-age-checker

A lightweight network-level proxy that blocks malicious or recently published npm packages by enforcing a minimum age (default: 30 days).

Prevents supply-chain attacks by rejecting packages that are too new.

## Setup

Add this line to your `C:\Windows\System32\drivers\etc\hosts` file:

```
[YOUR SERVER IP] registry.npmjs.org
```

Then run:

```cmd
npm config set registry http://registry.npmjs.org/
```

**Example:**

```cmd
npm install lodash
# → Allowed (if old enough)

npm install some-new-malicious-package
# → 403 Forbidden - "some-new-malicious-package@latest" is only 26.2 days old (minimum: 30 days)
```

## Features

- Checks publish time of the exact version or `latest` tag
- Tiny & fast C# proxy (single binary)
- Minimal overhead
- Works with all npm clients
- Easy self-hosting

## Self-Hosting

1. Build the .NET project (or use the prebuilt binary)
2. Set environment variable (optional):

```env
MIN_AGE_DAYS=30
```

3. Run the executable (listens on port 3251 by default)

4. Point your hosts file or npm config to `http://your-server:3251`

## Configuration

- `MIN_AGE_DAYS` – Minimum package age in days (default 30)
- Runs on port 3251
- Forwards all other requests to the real npm registry

## How It Works

The proxy intercepts requests to `registry.npmjs.org`, checks the package's publish time via the npm metadata, and blocks installation if the package is younger than the configured threshold.