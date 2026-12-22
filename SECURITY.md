# Security Policy

## 🛡️ Supported Versions

Only the latest release of ASF-Freebies receives security fixes. Please update to it before reporting a problem.

| Version | Supported |
|---------|-----------|
| Latest release | ✅ |
| Older releases | ❌ |

## 📣 Reporting a Vulnerability

**Please do not report security problems in public issues, discussions or pull requests.**

Report them privately through GitHub instead:

1. Go to the [Security tab](https://github.com/hemiipatu/ASF-Freebies/security) of this repository
2. Choose **Report a vulnerability** ([direct link](https://github.com/hemiipatu/ASF-Freebies/security/advisories/new))
3. Describe the problem, the affected version, and the steps to reproduce it

Only the maintainer can see the report. You will get a reply as soon as possible, and you will be kept informed while a fix is prepared. Once a fix is released, the advisory is published and you are credited unless you ask not to be.

## 🔒 Scope

Security problems include:

- Using the plugin's API (`/Api/Freebies`) without ASF's IPC password when one is set
- Commands that work without the access they need
- Text from Steam, the community list or GamerPower running as code in the page
- Anything that makes a bot buy something or give away account data

Not security problems here: Steam refusing a claim, a wrong or missing offer, and problems in ASF itself, which belong to
[ArchiSteamFarm](https://github.com/JustArchiNET/ArchiSteamFarm/security).
