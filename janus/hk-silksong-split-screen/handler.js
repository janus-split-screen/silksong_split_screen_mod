// Hollow Knight: Silksong, all in one game - Unity 6 (Mono), native Linux build. The game has no multiplayer;
// co-op comes from the Split Screen mod, which is downloaded from its repository (newest release), with BepInEx
// 5.4.23.6 and Doorstop from BepInEx's: up to 4 players in ONE game (Game.localMultiplayer), which gets every player's controller. One shared
// view that splits when the players are far apart.
//
// The handler "hollow-knight-silksong" of the handler hub is something else: a game for every player, connected by
// the SSMP mod. Both can be installed. Janus takes the first folder by name, and "hk-..." comes before
// "hollow-knight-..."; take this folder away to have the other one back. Both use the same saves of a profile.
//
// - Mod and loader are put into the per-session mirror: the Steam install is never written. A BepInEx in the install,
//   and its mods, stay out of these sessions (mirrorExclude).
// - Unity finds its data folder beside the real path of the executable, and keeps its "already running" lock
//   there: the mirror has a real copy of that one file, not a link.
// - Doorstop (LD_PRELOAD) is only put in front of the game's own process, so gamescope and the container tools
//   never load it.
// - Every profile has its own home and so its own saves (isolation "full").
// - Goldberg: the game starts without Steam, so nothing here can reach the real achievements or the Steam Cloud.
// - The mod's options changed in the game are kept per profile (keepOptions): the mirror is rebuilt at every launch.
// - The mod skips the questions of the very first start (language, picture size, brightness).
// - Steam Input mode has no reliable order of the controllers, so it is off.
Game.appid = 1030300;
Game.minimumJanusVersion = "1.0.4";
Game.name = "Hollow Knight: Silksong";
Game.maxPlayers = 4;
Game.localMultiplayer = true;
Game.localJoin = true;             // Start on another controller joins the running game
Game.lateJoin = false;             // older Janus: a late joiner would get a game of their own
Game.isolation = "full";
Game.borderless = false;
Game.steamInput = false;
Game.goldberg = true;
Game.mirrorCopyInstead = ["Hollow Knight Silksong"];
Game.mirrorExclude = ["unity.lock", "BepInEx", "libdoorstop.so", "run_bepinex.sh", ".doorstop_version", "changelog.txt"];
Game.hostPlayer = 1;
Game.hostNote = "The game is saved in this profile";

// --- The mod: the newest release of its repository -------------------------------
// Looked up at every launch and kept in ~/.local/share/janus/mods/; offline, the one from last time is used.
// While the repository is private only GitHub's own tool can get at it: log in with "gh auth login".
const REPO = "janus-split-screen/silksong_split_screen_mod";
const modDir = ctx => ctx.profilesDir.replace(/\/profiles\/?$/, "") + `/mods/${ctx.appid}/split-screen`;

// The newest release: {tag, to(path): downloads its SplitScreen.dll}.
function newest() {
  try {
    const r = Janus.fetchJson(`https://api.github.com/repos/${REPO}/releases/latest`, {timeout: 10});
    const a = r.assets.find(a => a.name === "SplitScreen.dll");
    const sha = (a.digest || "").replace(/^sha256:/, "");
    return {tag: r.tag_name, to: p => Janus.download(a.browser_download_url, p,
            sha ? {sha256: sha, label: "Split Screen " + r.tag_name} : {label: "Split Screen " + r.tag_name})};
  } catch (e) {
    const gh = args => {
      const r = Janus.run(["gh", "release", ...args, "-R", REPO], {timeout: 60});
      if (r.code !== 0) throw new Error(r.stderr.trim() || e.message);
      return r.stdout;
    };
    const tag = JSON.parse(gh(["view", "--json", "tagName"])).tagName;
    return {tag, to: p => gh(["download", tag, "-p", "SplitScreen.dll", "-O", p, "--clobber"])};
  }
}

// Path of the newest SplitScreen.dll there is.
function fetchMod(ctx) {
  const dir = modDir(ctx), current = `${dir}/current.txt`, dll = `${dir}/SplitScreen.dll`;
  const have = Janus.exists(current) && Janus.exists(dll) ? Janus.readFile(current).trim() : "";
  try {
    const r = newest();
    if (r.tag !== have) {
      const tmp = `${dir}/download.dll`;
      Janus.mkdir(dir);
      r.to(tmp);
      Janus.copy(tmp, dll);
      Janus.remove(tmp);
      Janus.writeFile(current, r.tag + "\n");
      Janus.log(`Split Screen ${r.tag} downloaded`);
    }
  } catch (e) {
    if (!have)
      throw new Error(`The Split Screen mod couldn't be downloaded from github.com/${REPO}: ${e.message} ` +
                  "Check the internet connection. While the repository is private, log in with \"gh auth login\".");
    Janus.warn(`Couldn't look for a newer Split Screen mod; using ${have}.`);
  }
  return dll;
}

const BEPINEX = {
  url: "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_linux_x64_5.4.23.6.zip",
  sha256: "f8ac87a97fb1ef85451c04ace1fddb7dd7eb0b079c179b989d6bc462c98bd365",
};

function fetchBepInEx(ctx) {
  const zip = `${modDir(ctx)}/BepInEx-5.4.23.6.zip`;
  if (!Janus.exists(zip)) Janus.download(BEPINEX.url, zip, {sha256: BEPINEX.sha256, label: "BepInEx 5.4.23.6"});
  return zip;
}

Janus.addOption("start", {
  label: "Start with",
  description: "Last save: straight into player 1's last game, or a new one if there is none. " +
               "New game: in a free save slot. Main menu: player 1 chooses, then everybody is there.",
  type: "choice", choices: ["Last save", "New game", "Main menu"], default: "Last save"});
Janus.addOption("importSave", {
  label: "Copy my Steam saves",
  description: "Copy your own saves into a profile that has none yet. It is a copy: " +
               "the real saves are never written. Nobody: everybody starts their own game.",
  type: "choice", choices: ["Nobody", "Only the Steam account's player", "Every player 1"], default: "Nobody"});

Game.launchMessage =
  "Everybody plays in the same game. It is saved in player 1's profile.\n\n" +
  "Somebody is down? Stand next to them and hold Up: you share your masks.\n\n" +
  "To leave a room, everybody goes to the same exit. " +
  "Options and leaving: in the pause menu.";

const DATA = ".config/unity3d/Team Cherry/Hollow Knight Silksong";
// One folder per Steam account, with the save slots in it.
const slots = dir => Janus.glob(`${dir}/*/user[1-4].dat`);

function importSave(ctx) {
  const who = ctx.options.importSave;
  if (who === "Nobody" || (who !== "Every player 1" && !ctx.profile.owner)) return;
  const dst = `${ctx.home}/${DATA}`;
  if (slots(dst).length) return;
  const found = slots(`~/${DATA}`);
  if (!found.length) { Janus.warn("No save of Silksong found to copy. A new game starts."); return; }
  // The account whose folder has the most saves; its files go into this player's folder.
  const by = {};
  for (const f of found) { const d = f.slice(0, f.lastIndexOf("/")); (by[d] = by[d] || []).push(f); }
  const src = Object.keys(by).sort((a, b) => by[b].length - by[a].length)[0];
  const account = (BigInt(ctx.profile.steamId) - 76561197960265728n).toString();
  Janus.mkdir(`${dst}/${account}`);
  for (const f of by[src]) Janus.copy(f, `${dst}/${account}/${f.split("/").pop()}`);
  Janus.log("saves copied");
}

// The mod's options file lives in the profile's home; the mirror gets a link to it.
function keepOptions(ctx) {
  const name = "splitscreen.coop.cfg", dir = `${ctx.home}/.config/splitscreen-silksong`;
  Janus.mkdir(dir);
  if (!Janus.exists(`${dir}/${name}`)) Janus.writeFile(`${dir}/${name}`, "");
  Janus.mkdir(`${ctx.gameDir}/BepInEx/config`);
  Janus.symlink(`${dir}/${name}`, `${ctx.gameDir}/BepInEx/config/${name}`);
}

Game.onGameResolved = function (info) {
  if (info.isProton)
    Janus.error("This needs the Linux version of Silksong. In Steam: Properties, Compatibility, don't force a Proton version.");
};

Game.onMirrorReady = function (ctx) {
  const mod = fetchMod(ctx);
  Janus.extract(fetchBepInEx(ctx), ctx.gameDir);
  Janus.mkdir(`${ctx.gameDir}/BepInEx/plugins`);
  Janus.copy(mod, `${ctx.gameDir}/BepInEx/plugins/SplitScreen.dll`);
  // Unity 6 removes the loader's object when the first scene comes, unless it is hidden.
  Janus.writeFile(`${ctx.gameDir}/BepInEx/config/BepInEx.cfg`, "[Chainloader]\n\nHideManagerGameObject = true\n");
  keepOptions(ctx);
};

Game.buildCommand = function (ctx) {
  return ["/bin/sh", "-c",
          'LD_PRELOAD="$SS_DOORSTOP_LIB${LD_PRELOAD:+:$LD_PRELOAD}" exec "$@"',
          "silksong", `${ctx.gameDir}/Hollow Knight Silksong`];
};

Game.play = function (ctx) {
  importSave(ctx);
  ctx.env.DOORSTOP_ENABLED = "1";
  ctx.env.DOORSTOP_TARGET_ASSEMBLY = `${ctx.gameDir}/BepInEx/core/BepInEx.Preloader.dll`;
  ctx.env.SS_DOORSTOP_LIB = `${ctx.gameDir}/libdoorstop.so`;
  // Steam's "don't look at this controller" lists (Janus started from Steam) name the same Xbox pad
  // that Janus's virtual ones pretend to be.
  ctx.env.SDL_GAMECONTROLLER_IGNORE_DEVICES = "";
  ctx.env.SDL_GAMECONTROLLER_IGNORE_DEVICES_EXCEPT = "";

  if (ctx.width && ctx.height)
    // Unity's own arguments are only good for the start; the mod keeps the size.
    ctx.gameArgs.push("-screen-fullscreen", "0", "-screen-width", String(ctx.width), "-screen-height", String(ctx.height),
                      "--ss-size", `${ctx.width}x${ctx.height}`);
  const players = ctx.players || [], n = ctx.numPlayers || players.length || 1;
  ctx.gameArgs.push("--ss-players", String(n),
                    "--ss-load", {"New game": "new", "Main menu": "menu"}[ctx.options.start] || "last");
  const names = players.map(p => p.profile.name.replace(/[,\s]+/g, " ").replace(/^[\s-]+/, "").trim());
  if (names.some(x => x)) ctx.gameArgs.push("--ss-names", names.join(","));
};
