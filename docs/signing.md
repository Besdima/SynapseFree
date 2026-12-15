# Code signing with Azure Artifact Signing

Release builds are signed with [Azure Artifact Signing](https://learn.microsoft.com/azure/artifact-signing/)
(formerly *Trusted Signing*) by [`.github/workflows/release.yml`](../.github/workflows/release.yml). The workflow
signs `SynapseFree.exe`, `SynapseFree.dll` and `SynapseFree.Core.dll` (in both the MSI and the zip) and the MSI itself.
The bundled .NET runtime files are already signed by Microsoft.

Signing is switched on automatically once the `ARTIFACT_SIGNING_ACCOUNT` variable exists. Until then releases are
built unsigned. GitHub signs in to Azure with OpenID Connect (OIDC), so no Azure password or secret is stored in GitHub.

## 1. In Azure (one-time)

1. **Artifact Signing account:** already created. Note its **region** and **name**.
2. **Identity validation:** in the account, complete *Identity validation* (Public). Microsoft verifies you before
   certificates can be issued, which can take a few days.
3. **Certificate profile:** create a *Public Trust* certificate profile linked to that identity validation, and note its
   **name**.
4. **An identity for GitHub:** in *Microsoft Entra ID → App registrations*, create an app (for example
   `SynapseFree GitHub signing`). Note its **Application (client) ID** and **Directory (tenant) ID**.
5. **Trust GitHub (OIDC):** in that app, go to *Certificates & secrets → Federated credentials → Add credential* and
   enter:
   - Scenario: *GitHub Actions deploying Azure resources*
   - Organization: `Besdima`, Repository: `SynapseFree`
   - Entity type: **Environment**, Environment name: **`release`**

   The subject is then `repo:Besdima/SynapseFree:environment:release`, and only the release job can sign.
6. **Permission to sign:** on the **certificate profile** (or the account), *Access control (IAM) → Add role
   assignment*, give the app registration from step 4 the role **Artifact Signing Certificate Profile Signer**.
7. Note your **subscription ID** (the subscription that contains the signing account).

## 2. In GitHub (one-time)

*Settings → Environments → **release*** (create it if it doesn't exist yet; the first release creates it too). You can
add protection rules here, for example required reviewers before anything gets signed.

**Environment secrets:**

| Name | Value |
|---|---|
| `AZURE_CLIENT_ID` | Application (client) ID from step 4 |
| `AZURE_TENANT_ID` | Directory (tenant) ID from step 4 |
| `AZURE_SUBSCRIPTION_ID` | Subscription ID from step 7 |

**Environment variables:**

| Name | Value |
|---|---|
| `ARTIFACT_SIGNING_ENDPOINT` | The endpoint for the account's region, e.g. `https://weu.codesigning.azure.net/` (West Europe), `https://neu.codesigning.azure.net/` (North Europe) or `https://eus.codesigning.azure.net/` (East US). It must match the region from step 1. |
| `ARTIFACT_SIGNING_ACCOUNT` | Account name from step 1 |
| `ARTIFACT_SIGNING_PROFILE` | Certificate profile name from step 3 |

## 3. Release

Push a version tag:

```powershell
git tag -a v0.4.0 -m "SynapseFree 0.4.0"
git push origin v0.4.0
```

The workflow signs the files and then checks every signature with `Get-AuthenticodeSignature`. It fails the release
rather than publishing a file whose signature isn't valid.

## Troubleshooting

- **`AADSTS70021` / no matching federated identity:** the federated credential's subject must be exactly
  `repo:Besdima/SynapseFree:environment:release`, and the job must use `environment: release`.
- **403 / not authorized to sign:** the app registration is missing the *Artifact Signing Certificate Profile Signer*
  role on the profile or account (role assignments can take a few minutes to apply).
- **Endpoint errors:** `ARTIFACT_SIGNING_ENDPOINT` doesn't match the account's region.
- **SmartScreen still warns right after the first signed release:** that's normal. SmartScreen reputation builds up
  as people download the signed files.
