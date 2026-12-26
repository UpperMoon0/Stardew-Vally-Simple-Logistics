# Simple Logistics

Drop your ore and coal in one chest and come back for the bars. Simple Logistics adds walkable copper pipes that move items between chests and machines.

## Build your first line

1. Craft a Transfer Pipe with one copper bar and five wood.
2. Place pipes between two chests. They connect as you build.
3. Right-click the pipe beside your supply chest, select the chest and choose **Pull**. Save your changes. Leave the other chest on **Receive**.

A brass arrow marks each Pull connection. If nothing moves, check for an arrow, free space at the destination and matching filters.

Select **Both** to load and collect through the same pipe. Switch between **Pull rules** and **Receive rules** to set filters and priorities independently.

## Try it on your farm

- **Mill your crops.** Connect a pipe to any edge of a completed mill. Set the mill and chest to Both to send eligible crops and collect finished goods after overnight processing.
- **Collect pond and tree products.** Choose Pull beside a fish pond, tapper or heavy tapper. Stock fish and complete pond requests by hand.
- **Ship selected goods.** Connect to a farm shipping bin or Mini-Shipping Bin and set a Receive **Allow** list on the bin side. Empty lists and Block pause sales. All qualities of each listed, shippable item qualify. With separate wallets, the host receives the proceeds. Sales are tied to the specific bin. Set the list again if the bin changes or a saved filter has no bin identity.
- **Work from the bank.** Point a land pipe straight at a crab pot up to three tiles away. Leave the gap clear. Set the pot and bait chest to Both to supply bait and bring the catch back.
- **Use one chest.** Place a pipe between your chest and furnace. Choose Both at each end to send ore and coal and return finished bars.

- **Smelt in parallel.** Run a supply line to several furnaces. Pull finished bars from the other side into a storage chest.
- **Feed a furnace from two lines.** Set Pull on an ore chest and a charcoal kiln. Connect both to the same furnace. Coal waits in the kiln until the furnace can start a recipe. Allow coal on the kiln route and ore on the chest route.
- **Sort a mining haul.** Give each receiving chest a filter for copper, iron or gold ore. Use priority to fill a preferred chest first.
- **Make charcoal.** Feed hardwood to a wood chipper and send its wood to a charcoal kiln. Keep enough wood available for a full batch.
- **Cross paths.** Use a bridge to keep two routes separate at a crossing. Close unwanted side connections between parallel lines.

## More stations

Set either Worm Bin to **Pull** and crab pots to **Both**. Block Bait and Deluxe Bait on the catch chest to reserve them for the pots. The bin starts another batch when the last bait leaves.

Collect from Auto-Grabbers and passive producers with Pull. Use Receive to supply incubators. Pipes also connect to Hoppers, shared Junimo Chests, kitchen refrigerators and Mini-Fridges.

Anvils and Deconstructors require a Receive **Allow** list. Send reforged trinkets to a separate chest to avoid spending more bars on the same item.

## Filters and connections

Choose a chest or machine in the pipe editor. Use **Allow** or **Block** to filter up to five item types per side. Search by name or item ID. Both the Pull and Receive rules must allow the item. Give preferred destinations **High** priority and overflow storage **Low** priority.

Multiple chests and finished machine outputs can supply a recipe together. For example, two wood chippers can feed one charcoal kiln. Run each source to the same machine and set each source to **Pull**. Only compatible stacks combine.

A junction joins open sides. A bridge keeps the two crossing lines separate. Removing a chest or machine resets that side and clears its filter and priority. A replacement starts on Receive unless you explicitly closed that side. Closed sides stay closed. A red collar means the pipe cannot find a supported source.

## Play together

Everyone on the farm can build and edit the same networks. They keep running when the player who built them leaves. Transfers involving an open chest pause until it closes. Farmhands can close a pipe connection to take over an automated machine by hand. If the host sees a compatibility warning, check that everyone has the same build before continuing.

## Installation

Install the same version on the host and every farmhand’s PC. Split-screen players share one installation.

1. Check the latest file for supported Stardew Valley versions and install [SMAPI](https://smapi.io/) on PC.
2. Close the game and extract the ZIP into the game's Mods folder. Keep the **NsTut.Automation** folder intact. When updating, replace the DLL and manifest there and keep your config.
3. Launch through SMAPI and open the crafting menu to find **Transfer Pipe**.

[Source code and routing guide](https://github.com/UpperMoon0/Stardew-Vally-Simple-Logistics)
