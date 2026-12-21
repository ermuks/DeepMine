using UnityEngine;

namespace DeepMine
{
    public sealed partial class MineAudio
    {
        // Only the mix uses wall time. Production, travel and the simulation RNG
        // must not be affected by lightening a busy shift.
        private float lastCrewBeat, lastPlayerBeat, nextRing, nextCart, receiptAt;
        private string lastPlayerHit;
        private int crewRun, cartTrips;
        private double arrival;
        private PassageVisit passage;
        private bool pendingFull, playerSale;
        private bool FieldAudible => world.StagePhase != StagePhase.Hub && !host.MenuOpen &&
            !host.Hud.Front.SystemOpen && !oilPlaying;

        private void ResetShiftSounds()
        {
            pendingFull = playerSale = false;
            receiptAt = -1;
            lastCrewBeat = lastPlayerBeat = -10;
            nextRing = nextCart = 0;
            lastPlayerHit = null;
            crewRun = 0;
            cartTrips = world.CartTrips;
            arrival = world.RelayArrivedAt;
            passage = world.LatestPassage;
        }

        private void PlayerImpact(string hit, float pan, float now)
        {
            // Keep the first attack. A fast pick still makes contact on each
            // audible stroke but the bright ore ring needs space to decay.
            bool flurry = hit == lastPlayerHit && now - lastPlayerBeat < .30f;
            lastPlayerBeat = now;
            lastPlayerHit = hit;
            if (hit == "ore")
            {
                if (flurry && now < nextRing) hit = "chip";
                else nextRing = now + .42f;
            }
            if (flurry) Play(hit, hit == "chip" ? .34f : .45f, 0, 2, pan * .45f);
            else PlayImpact(hit, pan);
        }

        private void WorkerImpact()
        {
            // Sparse crews retain every eligible hit. For sustained groups
            // alternate a foreground strike, a reply and a longer opening.
            float now = Time.unscaledTime;
            int beat = now - lastCrewBeat > .90f ? 0 : (crewRun + 1) % 3;
            float level = beat == 0 ? .22f : beat == 1 ? .14f : .17f;
            string sound = beat != 0 && workerHit == "ore" ? "chip" : workerHit;
            if (!Play(sound, level * workerWeight, 0, 0, workerPan)) return;
            lastCrewBeat = now;
            crewRun = beat;
            float gap = beat == 0 ? .30f : beat == 1 ? .46f : .59f;
            nextWorker = now + gap + .10f * (float)random.NextDouble();
        }

        private void WorkerSale(Agent agent)
        {
            // RecoverParts credits a trip before Sold, and only when the loaded
            // cart is physically at the post. Remote settlements don't count.
            bool cart = agent is WorkerAgent driver && driver.IsCartDriver && world.CartTrips > cartTrips;
            cartTrips = world.CartTrips;
            if (!FieldAudible || world.ReturningToPost) return;
            float now = Time.unscaledTime;
            if (playerSale || now - lastPlayerBeat < .25f || now < (cart ? nextCart : nextSale)) return;
            float gain = Proximity(agent.Motor.X, agent.Motor.Y, out float pan);
            if (gain < .14f) return;
            if (cart)
            {
                if (!Play("cart", .31f * gain, 0, 1, pan)) return;
                nextCart = now + 2.1f;
                nextSale = now + 1.6f;
            }
            else if (Play(world.ContinuousMining ? "cart" : "sale", .18f * gain, 0, 0, pan))
                nextSale = now + 2.6f;
        }

        private void TickDeliveries()
        {
            // EnterOffice sells the player's bag just before StageEnded. Let
            // the door close before the receipt, without delaying payment.
            float now = Time.unscaledTime;
            if (playerSale)
            {
                playerSale = false;
                if (world.ContinuousMining)
                {
                    if (FieldAudible) Play("cart", .31f, .44f, 2);
                }
                else if (world.StagePhase == StagePhase.Hub) receiptAt = now + .22f;
                else if (FieldAudible) Play("sale", .42f, .44f, 2);
            }
            if (receiptAt >= 0)
            {
                if (host.MenuOpen || host.Hud.Front.SystemOpen || world.StagePhase != StagePhase.Hub ||
                    oilPlaying || Effects <= 0) receiptAt = -1;
                else if (now >= receiptAt)
                {
                    receiptAt = -1;
                    Play("sale", .37f, .27f, 2);
                }
            }

            // Observe the same completed trips as the post lights and the
            // shortcut marker. Consume changes even when the field is hidden.
            if (arrival != world.RelayArrivedAt)
            {
                arrival = world.RelayArrivedAt;
                if (arrival >= 0 && world.RelayLoads > 0 && FieldAudible)
                {
                    var post = world.StageSalePoint;
                    float gain = Proximity(post.x, post.y, out float pan);
                    if (gain > .14f) Play("winch", .42f * gain, 1.4f, 2, pan);
                }
            }
            if (passage != world.LatestPassage)
            {
                passage = world.LatestPassage;
                if (passage == null || !FieldAudible) return;
                float gain = Proximity(passage.X, passage.Y, out float pan);
                if (gain > .14f) Play("passage", .36f * gain, 1.8f, 2, pan);
            }
        }
    }
}
