        // Add after Near(list,ut) in Metrics, before the normal M sampling gate.
        // Passive: CoMD directly, no GetWorldPos3D() early recalculation.
        if (ship.situation==Vessel.Situations.ORBITING && ship.parts.Count==5)
        foreach (var far in list.Where(x=>x!=ship && !x.loaded && x.packed && x.mainBody==ship.mainBody &&
            x.mainBody!=null && x.altitude<1000 && x.orbitDriver!=null && x.vesselTransform!=null))
        {
            var surface=far.mainBody.GetWorldSurfacePosition(far.latitude,far.longitude,far.altitude);
            var root=(Vector3d)far.vesselTransform.position;
            Log(F($"FAR {ut:F6} {Id(ship)} {Id(far)} {Time.frameCount} state={far.situation} ground={far.LandedOrSplashed} mode={far.orbitDriver.updateMode} r={(ship.CoMD-far.CoMD).magnitude:F3} geo={(ship.CoMD-surface).magnitude:F3} err={(far.CoMD-surface).magnitude:F3} root={(root-surface).magnitude:F3} local={far.localCoM.magnitude:F3}"));
        }
