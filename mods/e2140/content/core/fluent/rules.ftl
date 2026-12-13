## World
notification-game-saved = Game saved.
notification-game-loaded = Game loaded.

options-starting-units =
    .mcu-only = MCU only
    .economy = Economy Support
    .light-support = Light Support
    .heavy-support = Heavy Support

resource-name = Resources

faction-random =
    .name = Any
    .description = Random Faction
     A random faction is chosen at the start of the game

## defaults.yaml

notification-building-lose-conquered = Building lost to enemy.
notification-building-conquered = Building captured.

notification-unit-lost = Unit lost.
notification-structure-destroyed = Structure destroyed.

meta-husk-generic-name = Destroyed Vehicle


## player.yaml
notification-base-under-attack = Base under attack.
notification-insufficient-funds = Insufficient cash.


## RushProtection
dropdown-rush-protection-time =
    .label = Rush Protection
    .description = For specified period of time areas around spawn points are protected from enemies.
    Enemy units entering the protected area receive damage over time

options-rush-protection-time =
    .no-limit = No protection
    .options =
        { $minutes ->
            [one] { $minutes } minute
           *[other] { $minutes } minutes
        }

notification-rush-protection-enemy-attacking = Enemies are attacking!

label-rush-protection-time-countdown = Rush protection: {$time} remaining

notification-rush-protection-time-warning =
    { $minutes ->
        [one] Rush protection will be disabled in { $minutes } minute
        *[other] Rush protection will be disabled in { $minutes } minutes
    }
notification-rush-protection-disabled = Rush protection is disabled.


## ai.yaml
bot-easy =
    .name = Easy AI
bot-medium =
    .name = Medium AI
bot-hard =
    .name = Hard AI
bot-cheating =
    .name = Cheating AI

## map-generators.yaml

map-generator-opene2140 = Map Generator
map-generator-clear = Clear Terrain

label-random-map = Random Map
label-clear-map-generator-option-tile = Tile
label-clear-map-generator-choice-tile-clear =
   .label = Clear
label-clear-map-generator-choice-tile-water =
   .label = Water
label-clear-map-generator-choice-tile-sand =
   .label = Sand

label-opene2140-map-generator-option-seed = Seed

label-opene2140-map-generator-option-terrain-type = Terrain Type
label-opene2140-map-generator-choice-terrain-type-lakes =
   .label = Lakes
   .description = Open spaces with moderately sized lakes
label-opene2140-map-generator-choice-terrain-type-puddles =
   .label = Puddles
   .description = Open spaces with small ponds
label-opene2140-map-generator-choice-terrain-type-gardens =
   .label = Gardens
   .description = Featureful terrain with ponds, cliffs, and forests
label-opene2140-map-generator-choice-terrain-type-plots =
   .label = Plots
   .description = Loosely-packed terrain with ponds, cliffs, and forests
label-opene2140-map-generator-choice-terrain-type-plains =
   .label = Plains
   .description = Open spaces with sparse trees and cliffs
label-opene2140-map-generator-choice-terrain-type-parks =
   .label = Parks
   .description = Open spaces with light forestry and occasional cliffs
label-opene2140-map-generator-choice-terrain-type-woodlands =
   .label = Woodlands
   .description = Moderate forestry with occasional cliffs
label-opene2140-map-generator-choice-terrain-type-overgrown =
   .label = Overgrown
   .description = Narrow passages, dense forestry and moderate cliffs
label-opene2140-map-generator-choice-terrain-type-rocky =
   .label = Rocky
   .description = Moderate cliffs with light forestry
label-opene2140-map-generator-choice-terrain-type-mountains =
   .label = Mountains
   .description = Many long cliffs
label-opene2140-map-generator-choice-terrain-type-mountain-lakes =
   .label = Mountain Lakes
   .description = Lakes and many long cliffs
label-opene2140-map-generator-choice-terrain-type-oceanic =
   .label = Oceanic
   .description = Small islands separated by an ocean
label-opene2140-map-generator-choice-terrain-type-large-islands =
   .label = Large Islands
   .description = Large islands separated by an ocean
label-opene2140-map-generator-choice-terrain-type-continents =
   .label = Continents
   .description = Large bodies of land and water
label-opene2140-map-generator-choice-terrain-type-wetlands =
   .label = Wetlands
   .description = Loose mixtures of land and water
label-opene2140-map-generator-choice-terrain-type-narrow-wetlands =
   .label = Narrow Wetlands
   .description = Tight mixtures of land and water

label-opene2140-map-generator-option-symmetry = Symmetry
label-opene2140-map-generator-choice-mirror-none =
   .label = None
label-opene2140-map-generator-choice-symmetry-mirror-horizontal =
   .label = Mirror Horizontal
label-opene2140-map-generator-choice-symmetry-mirror-vertical =
   .label = Mirror Vertical
label-opene2140-map-generator-choice-symmetry-mirror-diagonal-tl =
   .label = Mirror Diagonal (Top-Left)
label-opene2140-map-generator-choice-symmetry-mirror-diagonal-tr =
   .label = Mirror Diagonal (Top-Right)
label-opene2140-map-generator-choice-symmetry-mirror-2-rotations =
   .label = 2 Rotations
label-opene2140-map-generator-choice-symmetry-mirror-3-rotations =
   .label = 3 Rotations
label-opene2140-map-generator-choice-symmetry-mirror-4-rotations =
   .label = 4 Rotations
label-opene2140-map-generator-choice-symmetry-mirror-5-rotations =
   .label = 5 Rotations
label-opene2140-map-generator-choice-symmetry-mirror-6-rotations =
   .label = 6 Rotations
label-opene2140-map-generator-choice-symmetry-mirror-7-rotations =
   .label = 7 Rotations
label-opene2140-map-generator-choice-symmetry-mirror-8-rotations =
   .label = 8 Rotations

label-opene2140-map-generator-option-shape = Bounds Shape
label-opene2140-map-generator-choice-shape-square =
   .label = Rectangle
   .description = Full size terrain generation
label-opene2140-map-generator-choice-shape-circle-mountain =
   .label = Circle in mountains
   .description = Terrain generation is constrained by a circular mountain range
label-opene2140-map-generator-choice-shape-circle-water =
   .label = Circle in water
   .description = Terrain generation is constrained to a circle enclosed by water

label-opene2140-map-generator-option-players = Players

label-opene2140-map-generator-option-resource-grouping = Resource Grouping
label-opene2140-map-generator-choice-resource-grouping-tiny =
   .label = Tiny patches
label-opene2140-map-generator-choice-resource-grouping-small =
   .label = Small patches
label-opene2140-map-generator-choice-resource-grouping-normal =
   .label = Normal patches
label-opene2140-map-generator-choice-resource-grouping-large =
   .label = Large patches
label-opene2140-map-generator-choice-resource-grouping-huge =
   .label = Huge patches

label-opene2140-map-generator-option-resource-density = Resource Density
label-opene2140-map-generator-choice-resource-density-none =
   .label = None
label-opene2140-map-generator-choice-resource-density-players =
   .label = Scale with players
label-opene2140-map-generator-choice-resource-density-area-and-players =
   .label = Scale with area and players
label-opene2140-map-generator-choice-resource-density-area-very-low =
   .label = Scale with area (very low density)
label-opene2140-map-generator-choice-resource-density-area-low =
   .label = Scale with area (low density)
label-opene2140-map-generator-choice-resource-density-area-medium =
   .label = Scale with area (medium density)
label-opene2140-map-generator-choice-resource-density-area-high =
   .label = Scale with area (high density)
label-opene2140-map-generator-choice-resource-density-area-very-high =
   .label = Scale with area (very high density)
label-opene2140-map-generator-choice-resource-density-full =
   .label = Abundant

label-opene2140-map-generator-option-roads = Roads
label-opene2140-map-generator-option-deny-walled-areas = Obstruct walled areas

label-opene2140-map-generator-option-civilian-density = Junk Density
label-opene2140-map-generator-choice-civilian-density-none =
   .label = None
label-opene2140-map-generator-choice-civilian-density-low =
   .label = Low
label-opene2140-map-generator-choice-civilian-density-medium =
   .label = Medium
label-opene2140-map-generator-choice-civilian-density-high =
   .label = High
label-opene2140-map-generator-choice-civilian-density-very-high =
   .label = Very High
label-opene2140-map-generator-choice-civilian-density-max =
   .label = Maximum

# Encyclopedia

actor-encyclopedia-armor-heavy = Heavy
actor-encyclopedia-armor-medium = Medium
actor-encyclopedia-armor-light = Light

actor-encyclopedia-resistance-high = High
actor-encyclopedia-resistance-medium = Medium

actor-encyclopedia-armament-none = None

actor-encyclopedia-category-ed-buildings = ED - Buildings
actor-encyclopedia-category-ucs-buildings = UCS - Buildings
actor-encyclopedia-category-shared-buildings = Shared - Buildings
actor-encyclopedia-category-ed-vehicles = ED - Vehicles
actor-encyclopedia-category-ucs-vehicles = UCS - Vehicles
actor-encyclopedia-category-ed-infantry = ED - Infantry
actor-encyclopedia-category-ucs-infantry = UCS - Infantry
actor-encyclopedia-category-ed-ships = ED - Ships
actor-encyclopedia-category-ucs-ships = UCS - Ships
actor-encyclopedia-category-ed-aircraft = ED - Aircraft
actor-encyclopedia-category-ucs-aircraft = UCS - Aircraft
actor-encyclopedia-category-shared-aircraft = Shared - Aircraft

actor-encyclopedia-armor-label = Armor: { $armor }
actor-encyclopedia-armament-label = Armament: { $armament }
actor-encyclopedia-resistance-label = Resistance: { $resistance }
actor-encyclopedia-price-label = Price: { $price }
actor-encyclopedia-energy-none = Energy usage: None - contains a power generator
actor-encyclopedia-energy-supplies = Energy supplied: { $amount } energy units
actor-encyclopedia-energy-requirements = Energy requirements: { $amount } energy units
actor-encyclopedia-research-requirements = Research requirements: { $research }

## misc.yaml
actor-camera-name = camera
actor-waypoint-name = Waypoint
