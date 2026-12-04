# Signing the Canvario installer

**Today the installer and the viewer are not signed.** Windows SmartScreen will say "Windows protected your PC" the first time someone runs the installer, and they have to choose "More info", then "Run anyway". That is the honest state of a free download from a small project. This page says what the options are and what each one needs. It was checked on 13 November 2026; prices and rules change, so check the linked pages before acting.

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
2. Ask SignPath about the WebView2 package. If yes, apply; if no, decide between Azure Artifact Signing and staying unsigned.
3. Until a signature exists, offer the installer **and** the plain zip of the app folder, and say plainly on the download page that it is not signed and what the SmartScreen message will look like.

## Verifying a download today

Each release is built by the `release` workflow on GitHub, which runs `tools/Publish-Viewer.ps1 -Installer` on the source in this repository. Anyone can build the same thing themselves; the build is the real proof until a signature exists.

GitHub also keeps a signed build record for the installer and the zip of each release. With the GitHub command line installed, `gh attestation verify Canvario-Setup-<version>.exe --repo <owner>/<repository>` confirms the file was built by that workflow from this repository. It is not a Windows code signature and does not change the SmartScreen warning.


## Checksums, the package list and the vulnerability check (until signing is done)

Until the installer is signed, a person can still check what they downloaded and what is inside it:

- **`SHA256SUMS.txt`** is written beside the installer by `tools/Publish-Viewer.ps1 -Installer`: the SHA-256 of `Canvario-Setup-<version>.exe` and of `Canvario.exe`. Publish it with the download. To check a download in PowerShell: `Get-FileHash .\Canvario-Setup-0.1.1.exe -Algorithm SHA256` and compare.
- **`Canvario-packages.json`** is the list of packages inside the viewer, with their versions and the packages they pull in (WebView2 and DuckDB.NET today). It is a plain bill of materials from NuGet, not the CycloneDX format (that needs a tool installed). The file name only is kept, never a path on the build PC.
- **`tools/Check-Packages.ps1`** asks NuGet's advisory data about the packages the viewer, the command line and the MCP server ship, and fails on any **High** or **Critical** finding. It exits 2, "NOT CHECKED", when it cannot reach the data, never "clean". The CI runs it on every push and pull request.

None of this replaces signing: a checksum on the same web page as the download proves the file was not damaged, not that BPS made it.

## Azure Artifact Signing: setup (decided 2026-11-18)

BPS signs the Windows installers with **Azure Artifact Signing** (Basic, about $9.99 a month, 5,000 signatures a month; check Microsoft's pricing page). One signing account and one public-trust certificate profile sign every app (Viewer, Reader, and any later app): the certificate belongs to the publisher, not to an app. The Mac versions stay unsigned.

### One-time steps (a person does these in the Azure portal; nothing is automated)
1. A **paid** Azure subscription in the BPS tenant (pay-as-you-go; a free or trial one is refused). Register the resource provider **Microsoft.CodeSigning** on it.
2. Create an **Artifact Signing account** (choose the region; its endpoint looks like `https://eus.codesigning.azure.net`). Pick the Basic tier.
3. Give yourself the **Artifact Signing Identity Verifier** role on the account, then start **identity validation** for the organization (legal name, address, registration or tax documents). It can take hours to days. Microsoft's current rules on who may enroll (country, years in business) are on its FAQ page: if validation is refused, fall back to a code-signing certificate from a certificate authority.
4. When validation passes, create a **certificate profile** of type **Public Trust** linked to that validation.
5. Create a **service principal** (app registration) used only for signing, and give it the **Artifact Signing Certificate Profile Signer** role on the profile. Role names are as Microsoft's documentation gives them; the portal may word them slightly differently.

### Signing in the release workflow (the normal way; no secret)
1. On the app registration: **Certificates & secrets, Federated credentials, Add credential**, scenario **GitHub Actions deploying Azure resources**. Organization and repository: this repository's owner and name. Entity type: **Environment**, name `release`.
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
The scripts are built and refuse to run without the setup above; **signing has not been tried against a real account yet**. Until it is, the first signed release must be checked by hand: right-click the installer, Properties, Digital Signatures, and `signtool verify /pa`.

