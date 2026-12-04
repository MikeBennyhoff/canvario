# Signing the Canvario installer

**From version 0.1.1 the viewer and its installer are signed** with Azure Artifact Signing; the publisher is Bennyhoff Products And Services LLC. Version 0.1.0 is not signed. Windows SmartScreen may still say "Windows protected your PC" for a new release until enough people have run it: choose "More info", check the publisher name, then "Run anyway". The options below are kept as the record of the choice; they were checked on 13 November 2026, and prices and rules change.

## The options

| Option | Cost | What it needs | Who Windows shows as publisher |
|---|---|---|---|
| **Nothing yet** (now) | free | nothing | "Unknown publisher" and a SmartScreen warning |
| **SignPath Foundation**, free signing for open-source projects | free | the conditions below | **SignPath Foundation**, not BPS |
| **Azure Artifact Signing** (Microsoft, formerly Trusted Signing) | about $9.99 a month for up to 5,000 signatures (Basic) | an Azure subscription and identity validation of the organization; generally available to organizations in the US, Canada, the EU and the UK, and to individuals in the US and Canada | the validated legal name of the organization (BPS) |
| A paid code-signing certificate from a certificate authority | varies | identity validation; a hardware key or a cloud signing service | the name on the certificate |

A signature removes the "unknown publisher" label. It does not by itself remove the SmartScreen warning for a brand-new file: Windows also builds reputation from how many people download and run it. Expect the warning to ease over weeks, not vanish on day one.

## SignPath Foundation: the conditions

From SignPath's [terms](https://signpath.org/terms) (read 13 November 2026; they call it a draft code of conduct):

- An OSI-approved license for **all** components, with no commercial dual licensing, and **no proprietary components** (system libraries may be included).
- The team that signs must own the source repository and maintain the build scripts; the project must be actively maintained and **already released** in the form to be signed.
- Signed files must come from an **automated build of the code in the public repository**, which SignPath verifies; **each release is approved by hand**.
- Roles written down (authors, reviewers, approvers) and **multi-factor sign-in** for SignPath and the repository.
- A "**Code signing policy**" section in the repository or website that carries the line "Free code signing provided by SignPath.io, certificate by SignPath Foundation", lists the team, and includes a privacy statement.
- The product name in the file properties must match the project name and the version must be the same in each build.

## What stands in the way for Canvario

1. **Done:** the repository is public and the `release` workflow builds the installer from the public source. SignPath also asks that the project is already released in the form to be signed, so at least one unsigned release has to be published first.
2. **A possibly proprietary component.** The viewer uses Microsoft's WebView2 runtime (part of Windows 11, which counts as a system component) and the `Microsoft.Web.WebView2` NuGet package. We have not checked whether that package's license counts as "open source" for SignPath. **This must be asked of SignPath before anyone applies**; if the answer is no, the free route is closed and Azure Artifact Signing is the next step.
3. **The certificate would name SignPath Foundation as the publisher**, not BPS. Whether that is acceptable is a business decision.
4. **Team roles and a privacy statement** have to be written (the viewer makes no network connections of its own, which keeps the privacy statement short).

## Recommended order

1. Done: the repository is public and the `release` workflow (`.github/workflows/release.yml`) builds the installer.
2. Decided 2026-11-18: Azure Artifact Signing (setup below). SignPath was not applied for.
3. Offer the installer **and** the plain zip of the app folder.

## Verifying a download

Each release is built by the `release` workflow on GitHub, which runs `tools/Publish-Viewer.ps1 -Installer` on the source in this repository. Anyone can build the same thing themselves; a build you make yourself is not signed.

From 0.1.1, right-click the installer, **Properties**, **Digital Signatures**: the signer is Bennyhoff Products And Services LLC.

GitHub also keeps a signed build record for the installer and the zip of each release. With the GitHub command line installed, `gh attestation verify Canvario-Setup-<version>.exe --repo <owner>/<repository>` confirms the file was built by that workflow from this repository. It is separate from the Windows code signature.


## Checksums, the package list and the vulnerability check

A person can also check what they downloaded and what is inside it:

- **`SHA256SUMS.txt`** is written beside the installer by `tools/Publish-Viewer.ps1 -Installer`: the SHA-256 of `Canvario-Setup-<version>.exe` and of `Canvario.exe`. Publish it with the download. To check a download in PowerShell: `Get-FileHash .\Canvario-Setup-0.1.1.exe -Algorithm SHA256` and compare.
- **`Canvario-packages.json`** is the list of packages inside the viewer, with their versions and the packages they pull in (WebView2 and DuckDB.NET today). It is a plain bill of materials from NuGet, not the CycloneDX format (that needs a tool installed). The file name only is kept, never a path on the build PC.
- **`tools/Check-Packages.ps1`** asks NuGet's advisory data about the packages the viewer, the command line and the MCP server ship, and fails on any **High** or **Critical** finding. It exits 2, "NOT CHECKED", when it cannot reach the data, never "clean". The CI runs it on every push and pull request.

None of this replaces the signature: a checksum on the same web page as the download proves the file was not damaged, not that BPS made it.

## Azure Artifact Signing: setup (decided 2026-11-18)

BPS signs the Windows installers with **Azure Artifact Signing** (Basic, about $9.99 a month, 5,000 signatures a month; check Microsoft's pricing page). One signing account and one public-trust certificate profile sign every app (Viewer, Reader, and any later app): the certificate belongs to the publisher, not to an app. The Mac versions stay unsigned.

### One-time steps (a person does these in the Azure portal; nothing is automated)
1. A **paid** Azure subscription in the BPS tenant (pay-as-you-go; a free or trial one is refused). Register the resource provider **Microsoft.CodeSigning** on it.
2. Create an **Artifact Signing account** (choose the region; its endpoint looks like `https://eus.codesigning.azure.net`). Pick the Basic tier.
3. Give yourself the **Artifact Signing Identity Verifier** role on the account, then start **identity validation** for the organization (legal name, address, registration or tax documents). It can take hours to days. Microsoft's current rules on who may enroll (country, years in business) are on its FAQ page: if validation is refused, fall back to a code-signing certificate from a certificate authority.
4. When validation passes, create a **certificate profile** of type **Public Trust** linked to that validation.
5. Create a **service principal** (app registration) used only for signing, and give it the **Artifact Signing Certificate Profile Signer** role on the profile. Role names are as Microsoft's documentation gives them; the portal may word them slightly differently.

### Signing in the release workflow (the normal way; no secret)
1. On the app registration: **Certificates & secrets, Federated credentials, Add credential**, scenario **GitHub Actions deploying Azure resources**. Organization and repository: this repository's owner and name, and their numeric IDs (**Organization ID**, **Repository ID**). A repository made after mid-2026 sends the IDs in its sign-in subject, so leaving the placeholders in stops signing; `gh api repos/<owner>/<repository>` shows both (`owner.id` and `id`). Entity type: **Environment**, name `release`.
2. In the GitHub repository: **Settings, Environments**, create `release`, add yourself as **required reviewer**, and limit it to the `main` branch.
3. **Settings, Secrets and variables, Actions, Variables**: `AZURE_CLIENT_ID` (the app registration's client ID), `AZURE_TENANT_ID`, `SIGNING_ENDPOINT` (the account's **Account URI**), `SIGNING_ACCOUNT`, `SIGNING_PROFILE`. None is a secret.
4. Run **Actions, release** with **Sign the app and the installer** ticked, and approve the run.

### Signing on a build PC (only if the workflow cannot be used)
The app registration also needs a client secret; keep it in the password manager.

6. On the build PC, set `AZURE_TENANT_ID`, `AZURE_CLIENT_ID` and `AZURE_CLIENT_SECRET` for the signing session only. Never put them in a file in this repository.
7. Get the signing client library: the NuGet package **Microsoft.ArtifactSigning.Client** (it holds `Azure.CodeSigning.Dlib.dll`), and the Windows SDK's **signtool** (already on the build PC). Keep the dll outside the repository.
8. Copy `tools/signing-metadata.example.json` outside the repository, fill in the endpoint, account name and certificate profile name (no secret goes in it).

### Each release on a build PC
```
./tools/Publish-Viewer.ps1 -Out 'F:\full\path\empty-folder' -Installer -Version 0.1.2 -Sign -SigningMetadata 'F:\full\path\signing-metadata.json' -SigningDlib 'F:\full\path\Azure.CodeSigning.Dlib.dll'
```
This signs the app exe, builds the installer with it, signs the installer, and writes the checksums of the signed files. Only the installer and the main exe are signed (each signed file counts against the 5,000 a month); the uninstaller and the DLLs are not. `tools/Sign-Release.ps1` can also be run alone on any file. A signature removes the "Unknown publisher" label; SmartScreen may still warn on a brand-new file until it has been downloaded enough.

### Status
Signing in the release workflow worked on 2026-12-04 and 0.1.1 was published signed. Signing on a build PC has not been tried.
