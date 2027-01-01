# 📘 Installation Guide - ASF-Freebies

A step-by-step guide to install, verify, update and troubleshoot ASF-Freebies.

## 📋 Table of Contents

1. [Requirements](#️-requirements)
2. [Installation](#-installation)
3. [Building from Source](#️-building-from-source)
4. [Verification Steps](#-verification-steps)
5. [Updating](#-updating)
6. [Troubleshooting](#-troubleshooting)
7. [Uninstallation](#️-uninstallation)
8. [Security Notes](#-security-notes)
9. [Support and Related Resources](#-support-and-related-resources)

---

## ⚙️ Requirements

### Prerequisites Checklist

- [ ] **ASF 7.0.1.10**, `ASF-win-x64` or generic; ASF 6.3.11.7 needs ASF-Freebies 6.x ([ArchiSteamFarm releases](https://github.com/JustArchiNET/ArchiSteamFarm/releases))
- [ ] **ASF's IPC enabled** (the default) for the web page
- [ ] **Internet connection** to Steam and GitHub
- [ ] **A writable folder** for ASF, or `%LOCALAPPDATA%` is used for rules and history

### What Gets Installed

This installation will:
- ✅ Add one folder, `plugins\ASFFreebiesPlugin\`, to ASF
- ✅ Keep rules and history in its `data` folder
- ✅ **NOT** change ASF's own files, the registry or other plugins, except that it adds its menu entry to the copy of ASF-ui's
  start page that ASF-SAM makes, when ASF-SAM is installed

---

## 🚀 Installation

### Step 1: Download ASF-Freebies

Download the latest release from the
[releases page](https://github.com/hemiipatu/ASF-Freebies/releases/latest), or build it yourself (see
[Building from Source](#️-building-from-source)).

The zip's name ends in the ASF version it was built for, such as `ASFFreebiesPlugin-7.1.0.9-ASF-7.0.1.10.zip`.
Each release has one zip per ASF version: take the one that matches yours (see
[Which version do I need?](../README.md#which-version-do-i-need)).

### Step 2: Extract It

Stop ASF, then extract the zip into:

```
<ASF folder>\plugins\ASFFreebiesPlugin\
```

`ASFFreebiesPlugin.dll` and the `www` folder must be directly inside it.

### Step 3: Choose Whether to Claim at Once

By default, giveaways of paid games and DLC are claimed about half a minute after ASF starts. To look around first, create
`plugins\ASFFreebiesPlugin\data\settings.json` with:

```json
{ "Rules": { "Enabled": false } }
```

You can switch **Claim automatically** on later, on the page.

### Step 4: Start ASF

Open `http://localhost:1242/`, press **Ctrl+F5** once, and choose **Freebies** in the side menu.

![The Freebies page inside ASF-ui](images/free-now.png)

---

## 🛠️ Building from Source

### Requirements

- .NET SDK 11, git, python3 and curl, on Windows (Git Bash), Linux or WSL

### Build

```bash
git clone --recurse-submodules https://github.com/hemiipatu/ASF-Freebies.git
cd ASF-Freebies
tools/package.sh
```

Copy `dist/ASFFreebiesPlugin` into ASF's `plugins` folder.

---

## ✅ Verification Steps

### Check 1: It Loads

ASF's log shows `FreebiesPlugin 7.1.0.9 loaded` and `added a Freebies link to ASF-ui's menu` (with `next to SAM` when ASF-SAM
is installed too).

### Check 2: It Finds Offers

After about half a minute the line at the bottom of the page says when it last checked. Choose **All** in **Free now** to see
everything found, or send `freelist` to a bot.

### Check 3: Rules Are Saved

Change something in **Rules** and restart ASF: it is still set. The last line of the page shows the folder it is saved in.

![The Rules tab: what to claim, what to leave out, where to look, the pace and messages](images/rules.png)

---

## 🔄 Updating

ASF can update the plugin from this repository's releases: send `updateplugins stable ASFFreebiesPlugin`, or add
`ASFFreebiesPlugin` to **PluginsUpdateList** in ASF's config. It only installs a zip built for the ASF version you run, and
your rules, history and copies of collections are kept.

By hand:

1. Stop ASF
2. Replace `ASFFreebiesPlugin.dll` and the `www` folder with the new ones
3. **Keep** the `data` folder: it holds your rules, history and copies of collections

---

## 🐛 Troubleshooting

### Issue 1: "Page ... doesn't match plugin DLL ..."

**Cause:** The DLL and the `www` folder come from different versions.

**Solution:** Copy both from the same zip, restart ASF and press **Ctrl+F5**.

---

### Issue 2: The menu shows only SAM or only Freebies

**Solutions:**
1. Press **Ctrl+F5**: the browser may show an older copy of ASF-ui
2. Restart ASF: both plugins add their entry at start
3. Look for `couldn't add its menu link to ASF-SAM's page` in ASF's log. ASF needs to be able to write to that folder

---

### Issue 3: Nothing is claimed

**Solutions:**
1. Open **Queue**: next to each bot it says what it is waiting for
2. Check that the bot is logged in and that **Claim automatically** is on in **Rules**

More problems and answers: [README Troubleshooting](../README.md#-troubleshooting).

---

## 🗑️ Uninstallation

1. Stop ASF
2. Delete `plugins\ASFFreebiesPlugin`
3. Delete `%LOCALAPPDATA%\ASFFreebiesPlugin` if it exists

Games that were claimed stay in the library.

---

## 🔒 Security Notes

- **No installer:** everything is in the plugin's folder
- **No credentials:** the plugin uses the bots' existing connections. The page uses ASF's IPC password, kept in your browser
- **Network use:** Steam's store and change feed, the community list and plugin updates on GitHub, and GamerPower only if you
  switch it on. The page itself loads game pictures from Steam and, like ASF-ui, a font from Google Fonts

To report a vulnerability privately, see the [Security Policy](../SECURITY.md).

---

## 📚 Support and Related Resources

If you encounter issues not covered here:

1. **Check the main [README.md](../README.md)** for usage and troubleshooting
2. **Search GitHub issues:** https://github.com/hemiipatu/ASF-Freebies/issues
3. **Create a new issue** with:
   - Operating system, ASF and ASF-Freebies versions
   - Full error message
   - Steps to reproduce the issue

- [ArchiSteamFarm wiki](https://github.com/JustArchiNET/ArchiSteamFarm/wiki)
- [ASF-SAM](https://github.com/hemiipatu/ASF-SAM)

---

**Last Updated:** January 2027
