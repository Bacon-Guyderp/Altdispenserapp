# Merge Bridge

A 3D lane shooter in one file. Open `index.html` in a browser (it loads three.js and a font from a CDN, so you need to be online).

- **Move:** drag anywhere, or use the arrow keys / A and D. The squad fires by itself.
- **Left bridge:** an endless row of +5 gates that add soldiers.
- **Middle:** shoot the Merge gate until it turns green, then stand in front of it. Each merge multiplies the army and its firepower (X2, X3, ...), makes later + gates worth more, and upgrades the units. The head count has no limit.
- **Right bridge:** the red-cap horde and its brutes. Each red cap that reaches you costs a soldier; brutes hit much harder.
- Waves are endless and keep getting tougher. Beating your best wave earns a permanent upgrade, saved in the browser.

Difficulty is set in `waveSpec()`; unit tiers are in `TIERS`.
