---
title: Keep free Steam games before the offer ends
description: An ArchiSteamFarm plugin that finds paid Steam games and DLC while they are free to keep, and claims them for your bots.
---

ASF-Freebies is a plugin for ArchiSteamFarm. It watches Steam for paid games and DLC that are free to keep for a while, and adds them to your bots' libraries.

**[Install the plugin](../INSTALLATION_GUIDE.md)** [See more screenshots](../GALLERY.md)

![The Freebies page inside ASF: free offers with their art, time left and normal price](../images/free-now.png "What is free now, and how long is left")

<!-- columns -->

### You choose what counts

It starts with giveaways of paid games and DLC. Demos, playtests and always-free games are left out unless you want them, and each bot can have its own rules.

### It says why

Every offer it skips has a plain reason, and **Claim anyway** overrides your rules.

### It keeps to Steam's limit

Offers that end soonest are claimed first, below Steam's limit on how many an account can claim. It waits while you play on the account. [How it works](../../README.md#-components)

### It can't spend money

The plugin only asks Steam for free licences. It has no code that buys anything.

<!-- /columns -->

![The queue of three bots: one claiming, one waiting because the account is in use, one offline](../images/queue.png "Each bot's queue, and what it is waiting for")

## Before you use it

Claiming starts by itself about half a minute after ASF does. To look around first, turn it off before you start ASF: the [installation guide](../INSTALLATION_GUIDE.md) shows how.

Steam publishes no rule about claiming free licences automatically, so use it at your own risk, as with ASF itself. Each version of the plugin is built for one version of ASF. [Find the version you need](../../README.md#which-version-do-i-need)
