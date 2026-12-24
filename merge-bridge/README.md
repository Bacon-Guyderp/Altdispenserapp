# Merge Bridge

A 3D lane shooter in one file. Open `index.html` in a browser (it loads three.js and a font from a CDN, so you need to be online).

- **Move:** drag anywhere, or use the arrow keys / A and D. The squad fires by itself.
- **Left bridge:** an endless row of +1 gates that add soldiers.
- **Middle:** shoot the Merge gate until it turns green, then stand in front of it. Each merge multiplies firepower (X2, X3, ...) and upgrades the units.
- **Right bridge:** the red-cap horde and its brutes. Each red cap that reaches you costs a soldier; brutes hit much harder.
- Clear a level to choose an upgrade. Progress is saved in the browser.

Difficulty is set in `levelSpec()`; unit tiers are in `TIERS`.
