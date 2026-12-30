"use strict";

// www/commands.js without a browser: node --test ASFFreebiesPlugin.Tests/commands.test.js
const assert = require("node:assert/strict");
const test = require("node:test");
const { matching, offersFor, reading } = require("../ASFFreebiesPlugin/www/commands.js");

const read = (text) => reading(text, ["Alpha", "Beta"]);

test("what to offer follows the word being typed", () => {
	assert.equal(read("fr"), null);
	assert.equal(read("status Al"), null);
	assert.equal(read("freecheck "), null);
	assert.deepEqual(read("freec").what, ["command"]);
	assert.deepEqual(read("freelist b").what, ["bot"]);
	assert.deepEqual(read("freeclaim cop").what, ["bot", "offer"]);
	assert.deepEqual(read("freeclaim Alpha cop").what, ["offer"]);
	assert.deepEqual(read("freeadd 4").what, ["bot"]);
	assert.equal(read("freeadd Alpha 4"), null);
	assert.equal(read("freehistory Alpha 2"), null);
	assert.equal(read("freelist Alpha "), null);
});

test("after a comma, the next ID starts and the ones before aren't offered again", () => {
	const text = "freeskip alpha,BETA sub/1,wi";
	const found = read(text);
	assert.deepEqual([found.name, found.what, found.bots, found.piece, found.taken], ["freeskip", ["offer"], "alpha,BETA", "wi", ["sub/1"]]);
	assert.equal(text.slice(0, found.start), "freeskip alpha,BETA sub/1,");
	const items = [["sub/1", "Swift"], ["2", "Wind"], ["3", "Fern wing"]].map(([value, label]) => ({ value, label }));
	assert.deepEqual(matching(items, found).map((item) => item.value), ["2", "3"]);
	assert.deepEqual(matching(items, read("freeskip Alpha sub/1")), []);
});

test("each command offers what it can still change for that bot, giveaways first", () => {
	const offer = (Key, AppID, Name, Price, alpha, beta) => ({ Offer: { Key, AppID, Name, Price }, Bots: [{ Bot: "Alpha", State: alpha }, { Bot: "Beta", State: beta }] });
	const offers = [
		offer("10", 10, "Always Free", "", "queued", "owned"),
		offer("sub/1", 11, "Copper Tide", "£14.99", "queued", "claimed"),
		offer("sub/2", 12, "Night Tram", "£3.99", "skipped", "failed"),
		offer("sub/3", 13, "Paper Harbour", "£9.99", "owned", "ended"),
		offer("sub/4", 11, "Copper Tide Deluxe", "£19.99", "ended", "owned"),
		offer("sub/5", 0, "Added By Hand", "", "failed", "claimed"),
	];
	const values = (name, bot) => offersFor(name, offers, bot).map((item) => item.value);
	assert.deepEqual(values("freeclaim", "Alpha"), ["sub/1", "sub/2", "10", "sub/5"]);
	assert.deepEqual(values("freeskip", "Alpha"), ["sub/1", "10", "sub/5"]);
	assert.deepEqual(values("freecollect", "Alpha"), ["13"]);
	assert.deepEqual(values("freeclaim", "Beta"), ["sub/2"]);
	assert.deepEqual(values("freecollect", "Beta"), ["11", "10"]);
	assert.deepEqual(values("freeclaim", "Nobody"), []);
	assert.equal(offersFor("freeclaim", offers, "Alpha")[1].label, "Night Tram, skipped");
});
