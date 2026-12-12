// Generates style- and perspective-comparison images through the nas-image gateway in parallel.
// Reads the gateway address, key and default model from ~/.claude.json (never prints the key).
// Usage: node gen-styles.mjs                 -> every image below
//        node gen-styles.mjs styles           -> only the art-style batch
//        node gen-styles.mjs views            -> only the perspective batch
//        node gen-styles.mjs cross            -> only the five-style x two-view batch
//        node gen-styles.mjs cross2           -> only the second five-style x two-view batch
//        node gen-styles.mjs oil view-1-fp    -> only the named images
import { readFile, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const config = JSON.parse(await readFile(path.join(os.homedir(), ".claude.json"), "utf8"));
const env = config.mcpServers?.["nas-image"]?.env ?? {};
const key = env.OPENAI_API_KEY;
const base = (env.OPENAI_BASE_URL ?? "").replace(/\/+$/, "");
const model = env.OPENAI_IMAGE_MODEL;
if (!key || !base || !model) {
  console.error("nas-image configuration is incomplete in ~/.claude.json");
  process.exit(1);
}

// ---- batch 1: one scene, different art styles ----
const scene =
  "Game UI mockup, landscape 3:2 screenshot of an action roguelike game. Three-quarter top-down view of a sunny meadow with a dirt path, rounded trees and distant hills. In the center, a small hero with a red scarf holds a slender sword in the right hand and a flintlock pistol in the left, with a sword-arc trail on the right and a muzzle flash on the left, surrounded by several round dark fluffy shadow creatures. HUD: a row of red hearts at top-left, four item slots at bottom-center, three round skill icons at bottom-right, a small round minimap at top-right, and three upgrade cards with parchment frames across the lower middle. No text, no letters; icons and shapes only.";

const styles = [
  ["paper-cut", "Layered paper-cut papercraft diorama style: every form is cut from flat colored craft paper, stacked in layers with soft drop shadows between them, visible paper grain, a limited palette of warm pastel paper colors, handmade craft look."],
  ["ukiyoe", "Japanese ukiyo-e woodblock print style: bold black outlines, flat areas of muted indigo, vermilion and ochre, visible woodgrain texture, stylized cloud bands, Edo-period print aesthetic."],
  ["oil", "Thick impasto oil painting style: heavy visible brush and palette-knife strokes, rich saturated colors, dramatic light and shadow, canvas texture, classical oil painting look."],
  ["pencil", "Hand-drawn concept art sketch style: loose graphite pencil linework on cream sketch paper with a light watercolor wash, visible construction lines and hatching, rough spontaneous sketchbook look."],
  ["glass", "Stained glass window style: thick black lead outlines divide the image into faceted pieces of glowing translucent colored glass, light shining through, jewel tones, cathedral window aesthetic."],
  ["painted3d", "Stylized hand-painted 3D game art style: chunky stylized proportions, hand-painted textures with visible brush strokes, soft baked lighting, vibrant fantasy colors, like a classic hand-painted fantasy action RPG."],
];

// ---- batch 2: one art style, six camera perspectives ----
const look =
  "Ghibli-inspired anime game art with cel shading: hand-painted watercolor backgrounds, clean ink outlines, flat two-tone shading on characters, soft warm sunlight. ";
const hud =
  " Full game HUD overlaid on the screen edges: top-left a long red health bar with a small heart icon, a shorter blue ink gauge and a thin green stamina bar below it; top-right a round minimap with a few dots; bottom-center four square item slots with small icons, the first one highlighted; bottom-right three round skill icons with partial cooldown sweeps; bottom-left a small round dial with six tiny camera icons. No text, no letters, no numbers: icons, shapes and bars only.";

const views = [
  ["view-1-fp", "First-person view at eye level in a 3D action game. We look through the hero's eyes: in the lower foreground his right hand holds a flintlock pistol aimed at the center of the screen with a bright muzzle flash, his left hand holds a slender sword angled to the left, and the tail of a red scarf flutters at the top-left corner. In front of him a sunlit meadow clearing with a dirt path: three round dark fluffy shadow creatures with glowing eyes charge toward the camera, a tall stone golem stands in the middle distance, a wooden signpost and a treasure chest sit near a low stone wall, with rounded trees and distant hills on the horizon. A small crosshair sits in the center."],
  ["view-2-ots", "Over-the-shoulder third-person view in a 3D action game. The camera is close behind the hero's right shoulder; the hero, a small figure with a red scarf seen from behind, swings a slender sword in a wide glowing arc toward the right while firing a flintlock pistol to the left with a muzzle flash. He stands in a sunlit meadow arena with a dirt path and low stone walls; round dark fluffy shadow creatures with glowing eyes lunge at him from the front, a stone golem with a glowing weak point on its back faces away in the middle distance, and a treasure chest sits beside a rounded tree; distant hills on the horizon. A small crosshair sits slightly right of center."],
  ["view-3-top3d", "Top-down three-quarter 3D view, camera high above looking down at about 55 degrees, in an action roguelike. A wide sunlit meadow arena with a dirt path, low stone walls, rounded trees seen from above casting soft shadows, and an exit gate at the top. In the center the small hero with a red scarf: a wide sword-arc trail sweeps on his right and a pistol muzzle flash on his left. A horde of round dark fluffy shadow creatures with glowing eyes surrounds him from all sides, a stone golem with a glowing weak point on its back, a treasure chest, and a few glowing item orbs and coins scattered on the grass; several bullets fly outward in straight lines."],
  ["view-4-side25d", "2.5D side-scrolling view with depth, in an action game: the camera looks from the side at a slight downward angle, so the ground is a wide strip that recedes into the background. On the middle lane the small hero with a red scarf runs to the right, slashing a slender sword with a bright arc trail and firing a flintlock pistol. On the same lane shadow creatures approach from the right; more of them and a stone golem stand in the background lane; foreground grass and a low wall overlap the bottom edge. Raised stone ledges and floating wooden platforms are arranged for jumping, rounded trees stand in layers behind, distant hills and a few clouds in the background."],
  ["view-5-side2d", "Flat 2D side-scroller view, orthographic, like a page of a picture book: everything lies on a single flat plane with no depth. A flat ground line of grassy earth with a stone-tile platform and a floating wooden platform; the small hero with a red scarf, in profile facing right, is mid-jump with a sword slash arc in front of him while a pistol shot travels in a straight line to the right. Shadow creatures in profile stand on the ground ahead, a stone golem in profile with a glowing weak point on its back faces left, a treasure chest sits on the floating platform. Background of flat layered paper hills, a round sun and a few flat clouds, with a subtle paper grain texture."],
  ["view-6-top2d", "Flat 2D top-down view, orthographic, like a hand-drawn map on a sheet of paper: seen straight from above, everything lies on a single flat plane with no height. A meadow arena with a dirt path, round tree canopies seen from above, low stone walls drawn as lines, and an exit gate at the top. In the center the small hero with a red scarf seen from above, with a spinning sword ring around him and a pistol shot travelling in one direction. Many round shadow creatures seen from above are spread around him, a stone golem with a glowing weak point on its back, a treasure chest, and a pattern of small bullets flying in eight directions; subtle paper grain texture."],
];

// ---- batch 3: five other art styles, each in over-the-shoulder and top-down 3D ----
const cross = [
  {
    style: "real",
    art: "Photorealistic AAA game screenshot, realistic 3D rendering: physically based materials, natural sunlight and shadows, realistic human proportions, fine detail.",
    ots: "Over-the-shoulder third-person view in a realistic 3D action game. The camera is close behind the hero's right shoulder; the hero, a young adventurer in realistic human proportions wearing a red scarf, seen from behind, swings a steel longsword in a wide arc toward the right while firing an antique flintlock pistol to the left with a muzzle flash and smoke. He stands in a real sunlit countryside meadow with a dirt path and low dry-stone walls; dark smoky shadow creatures with glowing eyes lunge at him from the front, a hulking stone golem with a glowing weak point on its back faces away in the middle distance, and a wooden treasure chest sits beside an oak tree; real rolling hills on the horizon under a blue sky with clouds. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter 3D view, camera high above looking down at about 55 degrees, in a realistic action roguelike. A wide real sunlit countryside meadow with a dirt path, low dry-stone walls, oak trees seen from above casting soft shadows, and a wooden gate at the top. In the center the hero, a young adventurer in realistic proportions wearing a red scarf: a wide sword-arc trail sweeps on his right and a pistol muzzle flash on his left. A horde of dark smoky shadow creatures with glowing eyes surrounds him from all sides, a hulking stone golem with a glowing weak point on its back, a wooden treasure chest, a few glowing item orbs and coins scattered in the grass; several bullets fly outward in straight lines.",
  },
  {
    style: "cyber",
    art: "Cyberpunk neon game art: rain-soaked night city, glowing magenta and cyan neon lights reflected on wet asphalt, holographic displays, steam and haze, strong rim lighting, sleek sci-fi 3D rendering. Signs and screens show abstract glowing shapes, not letters.",
    ots: "Over-the-shoulder third-person view in a 3D action game. The camera is close behind the hero's right shoulder; the hero, a lean figure in a dark jacket and a red scarf, seen from behind, swings a glowing cyan energy blade in a wide arc toward the right while firing a heavy pistol to the left with a muzzle flash. He stands in a rain-soaked neon-lit city street at night with wet asphalt, glowing signs, steam vents and parked hover vehicles; hovering security drones and shadowy figures with glowing eyes close in from the front, and a large armored security mech with a glowing weak point on its back stands in the middle distance; tall buildings and holograms recede into the haze. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter 3D view, camera high above looking down at about 55 degrees, in an action roguelike. A wide rain-soaked city street intersection at night: wet asphalt with neon reflections, glowing signs along the sidewalks, parked hover vehicles, steam vents, and a metal gate at the top. In the center the hero, a lean figure in a dark jacket and a red scarf: a wide cyan energy-blade arc sweeps on his right and a pistol muzzle flash on his left. A swarm of hovering security drones and shadowy figures with glowing eyes surrounds him from all sides, a large armored security mech with a glowing weak point on its back, a supply crate, a few glowing item orbs and coins on the ground; several bullets fly outward in straight lines.",
  },
  {
    style: "gothic",
    art: "Dark gothic fantasy game art, grimdark: moonlit ruined cathedral, broken stone pillars and arches, iron braziers with flickering fire, drifting fog, deep shadows, cold blue moonlight against warm orange firelight, painterly dark fantasy 3D rendering.",
    ots: "Over-the-shoulder third-person view in a dark fantasy 3D action game. The camera is close behind the hero's right shoulder; the hero, a small knight in worn armor with a red scarf, seen from behind, swings a longsword in a wide pale arc toward the right while firing an old pistol to the left with a muzzle flash. He stands in a ruined cathedral courtyard at night with broken stone pillars, iron braziers with fire and drifting fog; shadow creatures with glowing eyes lunge at him from the front, a hulking stone gargoyle with a glowing weak point on its back faces away in the middle distance, and an iron-bound chest sits beside a broken arch; a pale moon and ruined spires on the horizon. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter 3D view, camera high above looking down at about 55 degrees, in a dark fantasy action roguelike. A wide ruined cathedral courtyard at night: cracked flagstones, broken stone pillars and arches seen from above, iron braziers with fire casting warm light, drifting fog, and a heavy iron gate at the top. In the center the hero, a small knight in worn armor with a red scarf: a wide pale sword-arc trail sweeps on his right and a pistol muzzle flash on his left. A horde of shadow creatures with glowing eyes surrounds him from all sides, a hulking stone gargoyle with a glowing weak point on its back, an iron-bound chest, a few glowing item orbs and coins on the flagstones; several bullets fly outward in straight lines.",
  },
  {
    style: "rubberhose",
    art: "1930s rubber hose cartoon style: hand-drawn vintage animation look, thick black ink outlines, pie-cut eyes, noodle limbs, white gloves, black-and-white with a sepia tint, film grain, soft vignette and slight film scratches; the hero's scarf is the only bright red element.",
    ots: "Over-the-shoulder third-person view. The camera is close behind the hero's right shoulder; the hero, a small cartoon character with pie-cut eyes, noodle limbs, white gloves and a red scarf, seen from behind, swings a sword in a wide swoosh toward the right while firing a cartoon pistol to the left with a star-shaped muzzle flash. He stands in a sunny cartoon meadow with a winding path and picket fences; round dark fuzzy shadow creatures with big glowing eyes bounce at him from the front, a big grumpy stone golem with a glowing weak point on its back faces away in the middle distance, and a treasure chest sits beside a lollipop tree; rolling hills and a smiling sun in the sky. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter view, camera high above looking down at about 55 degrees, in a cartoon action roguelike. A wide sunny cartoon meadow with a winding path, picket fences, lollipop trees seen from above casting simple shadows, and a gate at the top. In the center the hero, a small cartoon character with white gloves and a red scarf: a wide swoosh arc sweeps on his right and a star-shaped pistol flash on his left. A crowd of round dark fuzzy shadow creatures with big glowing eyes surrounds him from all sides, a big grumpy stone golem with a glowing weak point on its back, a treasure chest, a few glowing item orbs and coins on the grass; several cartoon bullets fly outward in straight lines.",
  },
  {
    style: "voxel",
    art: "Voxel art 3D style: everything is built from small cubes, like a detailed voxel diorama, with crisp edges, bright cheerful colors and soft ambient occlusion.",
    ots: "Over-the-shoulder third-person view in a 3D action game. The camera is close behind the hero's right shoulder; the hero, a small chunky voxel character with a red scarf, seen from behind, swings a blocky sword in a wide arc toward the right while firing a blocky pistol to the left with a muzzle flash. He stands in a voxel meadow with a dirt path and low stone walls; round dark voxel shadow creatures with glowing eyes lunge at him from the front, a blocky stone golem with a glowing weak point on its back faces away in the middle distance, and a voxel treasure chest sits beside a blocky tree; voxel hills and clouds on the horizon. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter 3D view, camera high above looking down at about 55 degrees, in a voxel action roguelike. A wide voxel meadow arena with a dirt path, low stone walls, blocky trees seen from above casting soft shadows, and a stone gate at the top. In the center the hero, a small chunky voxel character with a red scarf: a wide sword-arc trail sweeps on his right and a pistol muzzle flash on his left. A horde of round dark voxel shadow creatures with glowing eyes surrounds him from all sides, a blocky stone golem with a glowing weak point on its back, a voxel treasure chest, a few glowing item orbs and coins on the grass; several blocky bullets fly outward in straight lines.",
  },
].flatMap(({ style, art, ots, top }) => [
  [`x-${style}-ots`, `${art} ${ots}${hud}`],
  [`x-${style}-top3d`, `${art} ${top}${hud}`],
]);

// ---- batch 4: five more art styles, each in over-the-shoulder and top-down 3D ----
const cross2 = [
  {
    style: "wasteland",
    art: "Post-apocalyptic wasteland game art: sun-bleached desert of cracked earth and rusted wreckage, sandstorm haze, desaturated orange and brown palette, harsh midday sun, gritty stylized 3D rendering.",
    ots: "Over-the-shoulder third-person view in a 3D action game. The camera is close behind the hero's right shoulder; the hero, a scavenger in a dusty coat, goggles and a red scarf, seen from behind, swings a machete in a wide arc toward the right while firing a scrap-built pistol to the left with a muzzle flash. He stands in a ruined gas-station forecourt in the desert with rusted car wrecks, broken concrete barriers and a toppled road sign; feral shadow hounds with glowing eyes lunge at him from the front, a hulking scrap-metal golem with a glowing weak point on its back faces away in the middle distance, and a dented metal supply crate sits beside a wrecked car; dunes and half-buried skyscraper ruins on the horizon. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter 3D view, camera high above looking down at about 55 degrees, in an action roguelike. A wide desert arena of cracked earth: rusted car wrecks, broken concrete barriers, oil barrels and a wrecked bus seen from above casting hard shadows, and a scrap-metal gate at the top. In the center the hero, a scavenger in a dusty coat, goggles and a red scarf: a wide machete arc trail sweeps on his right and a pistol muzzle flash on his left. A pack of feral shadow hounds with glowing eyes surrounds him from all sides, a hulking scrap-metal golem with a glowing weak point on its back, a dented metal supply crate, a few glowing item orbs and coins on the ground; several bullets fly outward in straight lines.",
  },
  {
    style: "steampunk",
    art: "Steampunk game art: Victorian brass and copper machinery, gears, pipes and riveted iron, gas lamps, thick fog, warm sepia and brass palette with teal accents, painterly 3D rendering.",
    ots: "Over-the-shoulder third-person view in a 3D action game. The camera is close behind the hero's right shoulder; the hero, a small inventor in a long coat, goggles and a red scarf, seen from behind, swings a brass-hilted saber in a wide arc toward the right while firing a brass revolver to the left with a muzzle flash. He stands in a foggy cobblestone square of a Victorian city with brass pipes, a giant clock tower, gas street lamps and a moored airship in the sky; soot-black shadow creatures with glowing eyes lunge at him from the front, a hulking brass golem with a glowing weak point on its back faces away in the middle distance, and a brass-bound chest sits beside a steam vent; rooftops and chimneys fade into the fog. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter 3D view, camera high above looking down at about 55 degrees, in an action roguelike. A wide cobblestone square of a Victorian city: brass pipes and grates, a clockwork turntable, wooden crates and barrels, gas lamps casting warm pools of light, and an iron gate at the top. In the center the hero, a small inventor in a long coat, goggles and a red scarf: a wide saber arc trail sweeps on his right and a revolver muzzle flash on his left. A crowd of soot-black shadow creatures with glowing eyes surrounds him from all sides, a hulking brass golem with a glowing weak point on its back, a brass-bound chest, a few glowing item orbs and coins on the cobblestones; several bullets fly outward in straight lines.",
  },
  {
    style: "dunhuang",
    art: "Dunhuang mural style, ancient Chinese Buddhist cave fresco: flat mineral pigments of malachite green, azurite blue, cinnabar red and ochre on aged plaster, flowing ribbons and swirling cloud patterns, ornate halos and decorative borders, weathered cracked wall texture, flat shading.",
    ots: "Over-the-shoulder third-person view in an action game. The camera is close behind the hero's right shoulder; the hero, a small figure in flowing robes with a long red scarf trailing like a ribbon, seen from behind, swings a slender sword in a wide arc toward the right while firing an ornate pistol to the left with a muzzle flash. He stands in a painted celestial landscape of stylized mountains, swirling clouds, lotus ponds and a pavilion with upturned eaves; dark smoky shadow creatures with glowing eyes lunge at him from the front, a guardian stone lion with a glowing weak point on its back faces away in the middle distance, and a lacquered chest sits beside a stylized pine; flying ribbons and cloud scrolls fill the sky. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter view, camera high above looking down at about 55 degrees, in an action roguelike. A wide painted courtyard of a celestial palace: patterned stone floor, lotus ponds, stylized pines seen from above, cloud scrolls around the edges, and a red gate with a curved roof at the top. In the center the hero, a small figure in flowing robes with a long red scarf trailing like a ribbon: a wide sword-arc trail sweeps on his right and a pistol muzzle flash on his left. A horde of dark smoky shadow creatures with glowing eyes surrounds him from all sides, a guardian stone lion with a glowing weak point on its back, a lacquered chest, a few glowing item orbs and coins on the floor; several bullets fly outward in straight lines.",
  },
  {
    style: "toy",
    art: "Toy diorama style: the whole scene looks like a miniature playset made of glossy molded plastic, painted wood and felt, photographed with a tilt-shift lens so the foreground and background are softly blurred, bright saturated colors, soft studio lighting, cute chunky proportions.",
    ots: "Over-the-shoulder third-person view in a 3D action game. The camera is close behind the hero's right shoulder; the hero, a small chunky plastic toy figure with a red scarf, seen from behind, swings a plastic sword in a wide arc toward the right while firing a toy pistol to the left with a muzzle flash. He stands in a toy meadow with a felt-like dirt path, wooden block walls and round plastic trees; round dark plush shadow creatures with glowing eyes lunge at him from the front, a blocky stone golem toy with a glowing weak point on its back faces away in the middle distance, and a toy treasure chest sits beside a plastic tree; cardboard hills on the horizon. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter 3D view, camera high above looking down at about 55 degrees, in an action roguelike. A wide toy meadow playset with a felt-like dirt path, wooden block walls, round plastic trees seen from above casting soft shadows, and a toy gate at the top. In the center the hero, a small chunky plastic toy figure with a red scarf: a wide sword-arc trail sweeps on his right and a pistol muzzle flash on his left. A crowd of round dark plush shadow creatures with glowing eyes surrounds him from all sides, a blocky stone golem toy with a glowing weak point on its back, a toy treasure chest, a few glowing item orbs and coins on the felt grass; several toy bullets fly outward in straight lines.",
  },
  {
    style: "piying",
    art: "Chinese shadow puppetry style, piyingxi: translucent carved leather puppets in black, red and ochre with intricate cut-out patterns, held on thin sticks in front of a warmly backlit white cloth screen, soft colored light bleeding through the cut-outs, flat figures.",
    ots: "Over-the-shoulder third-person view in an action game. The camera is close behind the hero's right shoulder; the hero, a small jointed shadow puppet with a red scarf on thin sticks, seen from behind, swings a sword in a wide arc toward the right while firing a pistol to the left with a muzzle flash. He stands on a warmly backlit white cloth screen showing stylized cut-out trees, hills and a pavilion; dark cut-out shadow creatures with glowing eyes lunge at him from the front, a big stone golem puppet with a glowing weak point on its back faces away in the middle distance, and a cut-out treasure chest sits beside a tree; a wooden stage frame and lamp glow at the edges of the screen. A small crosshair sits slightly right of center.",
    top: "Top-down three-quarter view, camera high above looking down at about 55 degrees, in an action roguelike. A wide warmly backlit white cloth screen: a cut-out landscape of trees, hills and pavilions, a decorative border around the screen, and a cut-out gate at the top. In the center the hero, a small jointed shadow puppet with a red scarf on thin sticks: a wide sword-arc trail sweeps on his right and a pistol muzzle flash on his left. A crowd of dark cut-out shadow creatures with glowing eyes surrounds him from all sides, a big stone golem puppet with a glowing weak point on its back, a cut-out treasure chest, a few glowing item orbs and coins; several bullets fly outward in straight lines.",
  },
].flatMap(({ style, art, ots, top }) => [
  [`y-${style}-ots`, `${art} ${ots}${hud}`],
  [`y-${style}-top3d`, `${art} ${top}${hud}`],
]);

const groups = {
  styles: styles.map(([name, style]) => [name, `${style} ${scene}`]),
  views: views.map(([name, view]) => [name, `${look}${view}${hud}`]),
  cross,
  cross2,
};

const wanted = process.argv.slice(2);
const selected = [];
for (const [group, entries] of Object.entries(groups)) {
  if (!wanted.length || wanted.includes(group)) selected.push(...entries);
  else selected.push(...entries.filter(([name]) => wanted.includes(name)));
}

const PNG_SIGNATURE = Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
const scrub = (text) => String(text).replaceAll(key, "***");

async function generate([name, prompt]) {
  const started = Date.now();
  const res = await fetch(`${base}/images/generations`, {
    method: "POST",
    headers: { "Content-Type": "application/json", Authorization: `Bearer ${key}` },
    body: JSON.stringify({ model, prompt, size: "1536x1024", n: 1 }),
    signal: AbortSignal.timeout(570_000),
  });
  if (!res.ok) throw new Error(`HTTP ${res.status}: ${scrub(await res.text()).slice(0, 300)}`);
  const item = (await res.json()).data?.[0];
  let bytes;
  if (item?.b64_json) {
    bytes = Buffer.from(item.b64_json, "base64");
  } else if (item?.url) {
    bytes = Buffer.from(await (await fetch(item.url)).arrayBuffer());
  } else {
    throw new Error("the response contains no image");
  }
  const file = path.join(here, `style-${name}.${bytes.subarray(0, 8).equals(PNG_SIGNATURE) ? "png" : "jpg"}`);
  await writeFile(file, bytes);
  return `${name}: ok, ${bytes.length} bytes, ${Math.round((Date.now() - started) / 1000)}s -> ${file}`;
}

const results = await Promise.allSettled(selected.map(generate));
let failed = 0;
for (const r of results) {
  if (r.status === "fulfilled") console.log(r.value);
  else {
    failed += 1;
    console.log(`FAILED: ${scrub(r.reason?.message ?? r.reason)}`);
  }
}
process.exit(failed ? 1 : 0);
