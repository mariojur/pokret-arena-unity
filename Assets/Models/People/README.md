# Realistic people

The man, the woman and the first-person hands are made from data of the MakeHuman project (makehumancommunity.org),
released as CC0 1.0 (public domain, see LICENSE-CC0.md). Thank you to the MakeHuman community.

- Body mesh, shape targets, skeleton and weights: https://github.com/makehumancommunity/makehuman (the assets are CC0)
- Skins, clothes, shoes, hair, eyebrows, eyelashes, eyes: the "MakeHuman system assets" pack,
  https://files.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip

Used from the pack: female_casualsuit02, male_casualsuit06 (cut to shorts), shoes02, hair short02, short04, ponytail01,
bob01 and afro01, eyebrow001, eyebrow002, eyelashes01, low-poly eyes, and four "young" skins.
The clothes and shoes were changed: plain colours, no pictures or logos.

Everything here is written by `Assets/Editor/HumanBuilder.cs` (menu "Pokret Arena/Složi realistične ljude (MakeHuman)")
from the raw files in `Library/MakeHuman`, which is not in git. It only has to run again to change the bodies:
unpack the pack there (clothes, hair, eyebrows, eyelashes, eyes, skins) and add `3dobjs/base.obj`,
`rigs/default.mhskel`, `rigs/default_weights.mhw` and `targets/macrodetails` from the repository.
