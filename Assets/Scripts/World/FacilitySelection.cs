using System;
using System.Collections.Generic;

namespace MyFreshMushroom
{
    public sealed class FacilitySelection
    {
        internal HashSet<FacilityState> Registered { get; }
        public FacilityState Selected { get; private set; }
        public event Action<FacilityState> Changed;
        internal event Action Reselected;

        public FacilitySelection(IEnumerable<FacilityState> facilities)
        {
            Registered = new HashSet<FacilityState>(facilities);
        }

        public bool Select(FacilityState facility)
        {
            if (facility != null && !Registered.Contains(facility)) return false;
            if (ReferenceEquals(Selected, facility))
            {
                if (facility != null) Reselected?.Invoke();
                return false;
            }
            Selected = facility;
            Changed?.Invoke(Selected);
            return true;
        }
    }
}
