using System;
using System.Collections.Generic;
using BuildersToolkit.Server.Jobs;
using Sandbox.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Moves pistons to a position. A mod cannot set how far a piston is out, only its velocity, so it is steered there
    /// each frame, within its own speed and limits.
    /// </summary>
    public static class PistonDrive
    {
        const float TICKS = 60f;
        const float ARRIVED = 0.001f;
        const int GRACE_FRAMES = 60;

        /// <summary>A piston's state for undo.</summary>
        public struct State
        {
            public long PistonId;
            public float Position;
            public float Velocity;
        }

        public static State Capture(IMyPistonBase piston)
        {
            return new State
            {
                PistonId = piston.EntityId, Position = piston.CurrentPosition, Velocity = piston.Velocity
            };
        }

        /// <summary>Call once a frame, until it returns true: the piston is there, and stopped.</summary>
        public static bool Steer(IMyPistonBase piston, double position)
        {
            // The piston adds a 60th of its velocity a frame, so this lands on the position without overshooting.
            var left = (float)(position - piston.CurrentPosition);
            bool arrived = Math.Abs(left) < ARRIVED;
            float velocity = arrived ? 0f : MathHelper.Clamp(left * TICKS, -piston.MaxVelocity, piston.MaxVelocity);
            if (piston.Velocity != velocity)
                piston.Velocity = velocity;
            return arrived;
        }

        /// <summary>Puts pistons back as they were; one that cannot move (off, unpowered, overloaded) is given up on.</summary>
        public static IEnumerable<JobStep> Restore(List<State> states)
        {
            var pistons = new List<KeyValuePair<IMyPistonBase, State>>();
            float longest = 0;
            foreach (State state in states)
            {
                IMyEntity entity;
                var piston = MyAPIGateway.Entities.TryGetEntityById(state.PistonId, out entity)
                    ? entity as IMyPistonBase
                    : null;
                if (piston == null || piston.MarkedForClose)
                    continue;
                pistons.Add(new KeyValuePair<IMyPistonBase, State>(piston, state));
                if (piston.IsWorking && piston.MaxVelocity > 0)
                    longest = Math.Max(longest,
                        Math.Abs(state.Position - piston.CurrentPosition) / piston.MaxVelocity);
            }
            if (pistons.Count == 0)
                yield break;

            int start = MyAPIGateway.Session.GameplayFrameCounter, last = -1;
            int frames = (int)(longest * TICKS) + GRACE_FRAMES;
            while (MyAPIGateway.Session.GameplayFrameCounter - start < frames)
            {
                int frame = MyAPIGateway.Session.GameplayFrameCounter;
                if (frame != last)
                {
                    last = frame;
                    bool moving = false;
                    foreach (var pair in pistons)
                        if (!pair.Key.MarkedForClose && pair.Key.IsWorking && !Steer(pair.Key, pair.Value.Position))
                            moving = true;
                    if (!moving)
                        break;
                }
                yield return JobStep.Next;
            }
            foreach (var pair in pistons)
                if (!pair.Key.MarkedForClose)
                    pair.Key.Velocity = pair.Value.Velocity;
        }
    }
}
