using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace EmberIsle
{
    /// A place an ember may be hiding. Each run uses a different handful of them.
    /// Duplicate one in the scene and move it to add another hiding place.
    public class EmberSpot : MonoBehaviour
    {
        [Tooltip("Needs careful jumping to reach. Every run includes at least one of these.")]
        public bool tricky;

        [Tooltip("On another island, reached by boat. Every run includes two to four of these.")]
        public bool offshore;

        /// Picks well-spread spots, always with at least one tricky one and a few across the water.
        public static List<EmberSpot> Choose(IEnumerable<EmberSpot> all, int count, float spacing = 20f)
        {
            var pool = all.OrderBy(_ => Random.value).ToList();
            var chosen = new List<EmberSpot>();
            var first = pool.Find(s => s.tricky);
            if (first) chosen.Add(first);

            // Insist on generous gaps first, then settle for smaller ones until there are enough.
            void Fill(bool offshore, int upTo)
            {
                for (var gap = spacing; chosen.Count < upTo && gap > 0f; gap -= 3f)
                    foreach (var spot in pool)
                    {
                        if (chosen.Count >= upTo) break;
                        if (spot.offshore == offshore && !chosen.Contains(spot)
                            && chosen.All(c => Vector3.Distance(c.transform.position, spot.transform.position) >= gap)) chosen.Add(spot);
                    }
            }
            Fill(true, chosen.Count + Mathf.Min(Random.Range(2, 5), count - chosen.Count));
            Fill(false, count);
            Fill(true, count); // only if home has run out of places
            return chosen;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = tricky ? Palette.Cloak : Palette.Ember;
            Gizmos.DrawWireSphere(transform.position, 0.6f);
        }
    }
}
