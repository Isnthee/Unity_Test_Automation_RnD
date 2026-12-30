#if UNITY_EDITOR
// Fixed inference parameters from the delivered policies. No training scenes are needed.
using UnityEngine;
using Unity.MLAgents.Actuators;

namespace Gamekit2D
{
    internal sealed class EllenObjective
    {
        public string label;
        public int waypoint, kind;
        public Vector2 probe, focus;
        public bool wantSolid;
        public Rect area;
        public float autoShoot;
    }

    internal sealed class EllenStage
    {
        public string label, behaviorName, requiredItem;
        public int obsVersion, jumpBranch, attackBranch, stallSteps, enemyGateWaypoint;
        public bool enemies, exitsScene, isFinal;
        public Vector2 goal;
        public float goalRadius, goalHalfHeight, killY;
        public Rect enemyGateArea, platformObsArea;
        public Vector2[] waypoints, waypointSizes;
        public EllenObjective[] objectives;

        public int ObservationSize => obsVersion == 4 ? 63 : obsVersion == 3 ? 49 : obsVersion == 2 ? 42 : 29;
        public ActionSpec ActionSpec => attackBranch > 0
            ? ActionSpec.MakeDiscrete(3, jumpBranch, attackBranch)
            : ActionSpec.MakeDiscrete(3, jumpBranch);

        public static readonly EllenStage[] Route =
        {
            new EllenStage
            {
                label = "Zone1", behaviorName = "EllenZone1", requiredItem = "",
                obsVersion = 1, jumpBranch = 3, attackBranch = 0,
                goal = new Vector2(23f, -3.3f), goalRadius = 1.9f, goalHalfHeight = 0.9f,
                killY = -12, stallSteps = 750, enemies = false, exitsScene = true, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] {  },
                waypointSizes = new Vector2[] {  },
                objectives = new EllenObjective[]
                {
                }
            },
            new EllenStage
            {
                label = "Zone2", behaviorName = "EllenZone2", requiredItem = "",
                obsVersion = 1, jumpBranch = 3, attackBranch = 0,
                goal = new Vector2(37.5f, -6.9f), goalRadius = 1, goalHalfHeight = 3,
                killY = -12, stallSteps = 750, enemies = false, exitsScene = true, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] {  },
                waypointSizes = new Vector2[] {  },
                objectives = new EllenObjective[]
                {
                }
            },
            new EllenStage
            {
                label = "Zone3a", behaviorName = "Ellen", requiredItem = "",
                obsVersion = 1, jumpBranch = 2, attackBranch = 0,
                goal = new Vector2(70f, 3.017f), goalRadius = 1.5f, goalHalfHeight = 3,
                killY = -1.5f, stallSteps = 750, enemies = false, exitsScene = false, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] {  },
                waypointSizes = new Vector2[] {  },
                objectives = new EllenObjective[]
                {
                }
            },
            new EllenStage
            {
                label = "Zone3b", behaviorName = "EllenZone3b", requiredItem = "",
                obsVersion = 2, jumpBranch = 3, attackBranch = 0,
                goal = new Vector2(86.8f, 20.1f), goalRadius = 1.2f, goalHalfHeight = 1.2f,
                killY = -1.5f, stallSteps = 1000, enemies = false, exitsScene = false, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(80.4f, 3.1f), new Vector2(80.4f, 6.8f), new Vector2(80.4f, 10.9f), new Vector2(88f, 11.1f), new Vector2(96.5f, 24.9f), new Vector2(91.5f, 25.6f) },
                waypointSizes = new Vector2[] { new Vector2(1.5f, 1.5f), new Vector2(2.3f, 0.7f), new Vector2(2.3f, 0.7f), new Vector2(1.5f, 1.2f), new Vector2(1.6f, 1.2f), new Vector2(1.6f, 1.6f) },
                objectives = new EllenObjective[]
                {
                }
            },
            new EllenStage
            {
                label = "Zone3c", behaviorName = "EllenZone3c", requiredItem = "",
                obsVersion = 2, jumpBranch = 4, attackBranch = 0,
                goal = new Vector2(65.5f, 14.1f), goalRadius = 1.2f, goalHalfHeight = 1.5f,
                killY = 10, stallSteps = 750, enemies = false, exitsScene = false, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(81.2f, 20.1f), new Vector2(73.5f, 14.1f), new Vector2(70.2f, 14.1f) },
                waypointSizes = new Vector2[] { new Vector2(1f, 1.5f), new Vector2(1.5f, 1.5f), new Vector2(1f, 1.5f) },
                objectives = new EllenObjective[]
                {
                }
            },
            new EllenStage
            {
                label = "Zone3d", behaviorName = "EllenZone3d", requiredItem = "Key2",
                obsVersion = 3, jumpBranch = 4, attackBranch = 0,
                goal = new Vector2(-7.2f, 9.1f), goalRadius = 0.5f, goalHalfHeight = 2.5f,
                killY = 8, stallSteps = 750, enemies = true, exitsScene = true, isFinal = false,
                enemyGateWaypoint = 3, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(58f, 14.1f), new Vector2(45.5f, 14.1f), new Vector2(38f, 14.1f), new Vector2(26.5f, 14.1f), new Vector2(19f, 14.1f), new Vector2(12f, 14.1f), new Vector2(7f, 12.1f), new Vector2(-0.55f, 11.5f) },
                waypointSizes = new Vector2[] { new Vector2(1.2f, 1.5f), new Vector2(1.2f, 1.5f), new Vector2(1.2f, 1.5f), new Vector2(1.2f, 1.5f), new Vector2(1.2f, 1.5f), new Vector2(1.2f, 1.5f), new Vector2(1.5f, 1.2f), new Vector2(0.6f, 1f) },
                objectives = new EllenObjective[]
                {
                }
            },
            new EllenStage
            {
                label = "Zone2b", behaviorName = "EllenZone2b", requiredItem = "Key1",
                obsVersion = 2, jumpBranch = 4, attackBranch = 0,
                goal = new Vector2(-7.7f, -7.1f), goalRadius = 0.6f, goalHalfHeight = 2.5f,
                killY = -12, stallSteps = 750, enemies = false, exitsScene = true, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(28f, -7.1f), new Vector2(24.5f, -4.9f), new Vector2(4.5f, -7.1f) },
                waypointSizes = new Vector2[] { new Vector2(1.5f, 1.5f), new Vector2(0.7f, 0.8f), new Vector2(1.2f, 1.5f) },
                objectives = new EllenObjective[]
                {
                }
            },
            new EllenStage
            {
                label = "Zone4a", behaviorName = "EllenZone4a", requiredItem = "",
                obsVersion = 4, jumpBranch = 3, attackBranch = 3,
                goal = new Vector2(-41f, 0.85f), goalRadius = 1.8f, goalHalfHeight = 1.6f,
                killY = -50, stallSteps = 900, enemies = false, exitsScene = false, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(-3.5f, 0.85f), new Vector2(-10f, 0.85f), new Vector2(-17.3f, 0.85f), new Vector2(-22f, 4.85f), new Vector2(-24.9f, 3.7f), new Vector2(-29.3f, 3.7f), new Vector2(-30.87f, 1.4f) },
                waypointSizes = new Vector2[] { new Vector2(1f, 1.5f), new Vector2(1.2f, 1.5f), new Vector2(0.9f, 1.5f), new Vector2(1.7f, 1f), new Vector2(0.8f, 1f), new Vector2(0.7f, 1f), new Vector2(0.9f, 1f) },
                objectives = new EllenObjective[]
                {
                    new EllenObjective { label = "door1", waypoint = 0, kind = 0, probe = new Vector2(-7.47f, 2.4f), focus = new Vector2(-7.42f, 6.31f), wantSolid = false, area = new Rect(0f, 0f, 0f, 0f), autoShoot = 0 },
                    new EllenObjective { label = "box1", waypoint = 5, kind = 1, probe = new Vector2(0f, 0f), focus = new Vector2(-30.87f, 0.8f), wantSolid = false, area = new Rect(-33.5f, -2.5f, 4.2f, 4.5f), autoShoot = 0 },
                }
            },
            new EllenStage
            {
                label = "Zone4b", behaviorName = "EllenZone4b", requiredItem = "",
                obsVersion = 4, jumpBranch = 3, attackBranch = 3,
                goal = new Vector2(-79f, -2.5f), goalRadius = 1.6f, goalHalfHeight = 3.5f,
                killY = -50, stallSteps = 1200, enemies = true, exitsScene = false, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(-51.3f, 2.75f), new Vector2(-61f, 8.7f), new Vector2(-65f, 13f), new Vector2(-73.5f, 0.85f) },
                waypointSizes = new Vector2[] { new Vector2(1.1f, 0.8f), new Vector2(2f, 0.9f), new Vector2(2f, 0.9f), new Vector2(1f, 1.5f) },
                objectives = new EllenObjective[]
                {
                    new EllenObjective { label = "boxOnPad", waypoint = 0, kind = 1, probe = new Vector2(0f, 0f), focus = new Vector2(-51.2f, 1f), wantSolid = false, area = new Rect(-52.6f, 1f, 2.4f, 1.6f), autoShoot = 0 },
                    new EllenObjective { label = "spitterA", waypoint = 1, kind = 3, probe = new Vector2(0f, 0f), focus = new Vector2(-60.75f, 10f), wantSolid = false, area = new Rect(-64f, 8.2f, 6.5f, 3.6f), autoShoot = 0 },
                    new EllenObjective { label = "spitterB", waypoint = 2, kind = 3, probe = new Vector2(0f, 0f), focus = new Vector2(-65f, 14.2f), wantSolid = false, area = new Rect(-68f, 12.4f, 6f, 3.6f), autoShoot = 0 },
                    new EllenObjective { label = "door2", waypoint = 2, kind = 0, probe = new Vector2(-71.5f, 2.4f), focus = new Vector2(-71.36f, 14.28f), wantSolid = false, area = new Rect(0f, 0f, 0f, 0f), autoShoot = 0 },
                }
            },
            new EllenStage
            {
                label = "Zone4c", behaviorName = "EllenZone4c", requiredItem = "",
                obsVersion = 4, jumpBranch = 3, attackBranch = 3,
                goal = new Vector2(-1f, -31.1f), goalRadius = 1.4f, goalHalfHeight = 1.2f,
                killY = -50, stallSteps = 1200, enemies = true, exitsScene = false, isFinal = false,
                enemyGateWaypoint = 5, enemyGateArea = new Rect(-23f, -32f, 27f, 6f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(-41.5f, -40.1f), new Vector2(-40.2f, -35.1f), new Vector2(-34.5f, -31.1f), new Vector2(-27f, -31.1f), new Vector2(-19f, -31.1f), new Vector2(-4f, -31.1f) },
                waypointSizes = new Vector2[] { new Vector2(1.5f, 1.5f), new Vector2(1.9f, 0.8f), new Vector2(2.3f, 0.9f), new Vector2(2.8f, 0.9f), new Vector2(2.5f, 1.2f), new Vector2(1.5f, 1.5f) },
                objectives = new EllenObjective[]
                {
                }
            },
            new EllenStage
            {
                label = "Zone4d", behaviorName = "EllenZone4d", requiredItem = "",
                obsVersion = 4, jumpBranch = 4, attackBranch = 3,
                goal = new Vector2(-15.5f, -8.1f), goalRadius = 1.3f, goalHalfHeight = 1.2f,
                killY = -50, stallSteps = 1200, enemies = false, exitsScene = false, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(-1f, -26.2f), new Vector2(-1f, -22.1f), new Vector2(-18f, -17f), new Vector2(-1f, -12f), new Vector2(-12.5f, -12f) },
                waypointSizes = new Vector2[] { new Vector2(1.9f, 0.8f), new Vector2(1.9f, 0.8f), new Vector2(1.6f, 0.8f), new Vector2(1.6f, 0.8f), new Vector2(1.6f, 0.9f) },
                objectives = new EllenObjective[]
                {
                    new EllenObjective { label = "ride4", waypoint = 2, kind = 2, probe = new Vector2(0f, 0f), focus = new Vector2(-18f, -21.1f), wantSolid = false, area = new Rect(-19.2f, -22.2f, 2.4f, 2.2f), autoShoot = 0 },
                    new EllenObjective { label = "ride5", waypoint = 3, kind = 2, probe = new Vector2(0f, 0f), focus = new Vector2(-1f, -17.5f), wantSolid = false, area = new Rect(-2.2f, -18.6f, 2.4f, 2.2f), autoShoot = 0 },
                    new EllenObjective { label = "ride7", waypoint = 4, kind = 2, probe = new Vector2(0f, 0f), focus = new Vector2(-12.5f, -12.5f), wantSolid = false, area = new Rect(-13.7f, -13.6f, 2.4f, 2.2f), autoShoot = 0 },
                }
            },
            new EllenStage
            {
                label = "Zone4e", behaviorName = "EllenZone4e", requiredItem = "",
                obsVersion = 4, jumpBranch = 3, attackBranch = 3,
                goal = new Vector2(-72f, -17.1f), goalRadius = 1.7f, goalHalfHeight = 1,
                killY = -50, stallSteps = 1500, enemies = true, exitsScene = false, isFinal = false,
                enemyGateWaypoint = 2, enemyGateArea = new Rect(-75f, -9.5f, 52f, 7f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(-25.5f, -8.1f), new Vector2(-45f, -8.1f), new Vector2(-68.5f, -8.1f), new Vector2(-72f, -12.1f) },
                waypointSizes = new Vector2[] { new Vector2(1.3f, 1.5f), new Vector2(2f, 2.4f), new Vector2(1.5f, 2.4f), new Vector2(1.9f, 0.8f) },
                objectives = new EllenObjective[]
                {
                    new EllenObjective { label = "boxIntoShaft", waypoint = 0, kind = 1, probe = new Vector2(0f, 0f), focus = new Vector2(-23f, -9f), wantSolid = false, area = new Rect(-24.3f, -45f, 2.6f, 34f), autoShoot = 0 },
                }
            },
            new EllenStage
            {
                label = "Zone4f", behaviorName = "EllenZone4f", requiredItem = "",
                obsVersion = 4, jumpBranch = 4, attackBranch = 3,
                goal = new Vector2(-23f, -31.2f), goalRadius = 1.2f, goalHalfHeight = 1.2f,
                killY = -50, stallSteps = 1500, enemies = true, exitsScene = false, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(-66.5f, -15.9f), new Vector2(-34.5f, -16.6f), new Vector2(-28f, -16f), new Vector2(-25f, -15f) },
                waypointSizes = new Vector2[] { new Vector2(0.9f, 0.7f), new Vector2(1.5f, 1.4f), new Vector2(1.7f, 1f), new Vector2(0.9f, 1f) },
                objectives = new EllenObjective[]
                {
                    new EllenObjective { label = "doorA", waypoint = 1, kind = 0, probe = new Vector2(-36.9f, -14.5f), focus = new Vector2(-37.37f, -11.74f), wantSolid = false, area = new Rect(0f, 0f, 0f, 0f), autoShoot = 3.5f },
                    new EllenObjective { label = "ride1", waypoint = 2, kind = 2, probe = new Vector2(0f, 0f), focus = new Vector2(-27.8f, -16.4f), wantSolid = false, area = new Rect(-29f, -17.5f, 2.4f, 2.2f), autoShoot = 0 },
                }
            },
            new EllenStage
            {
                label = "Zone4g", behaviorName = "EllenZone4g", requiredItem = "Key3",
                obsVersion = 4, jumpBranch = 3, attackBranch = 3,
                goal = new Vector2(-1.5f, -40.1f), goalRadius = 1.4f, goalHalfHeight = 1.5f,
                killY = -50, stallSteps = 900, enemies = false, exitsScene = false, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(-10f, -45f, 20f, 50f),
                waypoints = new Vector2[] { new Vector2(-36f, -31.1f), new Vector2(-39.5f, -40.1f), new Vector2(-30.87f, -39.3f), new Vector2(-22.87f, -39.3f), new Vector2(-13.5f, -40.1f), new Vector2(-4.5f, -38.9f) },
                waypointSizes = new Vector2[] { new Vector2(1.5f, 1.2f), new Vector2(1.3f, 1.5f), new Vector2(0.95f, 1.6f), new Vector2(0.95f, 1.6f), new Vector2(1.6f, 1.5f), new Vector2(0.45f, 1f) },
                objectives = new EllenObjective[]
                {
                }
            },
            new EllenStage
            {
                label = "Zone4h", behaviorName = "EllenZone4h", requiredItem = "",
                obsVersion = 4, jumpBranch = 3, attackBranch = 3,
                goal = new Vector2(7.4f, 0.9f), goalRadius = 0.9f, goalHalfHeight = 2.5f,
                killY = -50, stallSteps = 900, enemies = false, exitsScene = true, isFinal = false,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] { new Vector2(-1.5f, -40.2f), new Vector2(5f, -40.2f), new Vector2(5f, -20f), new Vector2(5f, 0.95f) },
                waypointSizes = new Vector2[] { new Vector2(0.8f, 1.2f), new Vector2(1.6f, 1f), new Vector2(2f, 3f), new Vector2(1.9f, 1f) },
                objectives = new EllenObjective[]
                {
                    new EllenObjective { label = "door4", waypoint = 0, kind = 0, probe = new Vector2(1.97f, -38.6f), focus = new Vector2(-4.51f, -34.7f), wantSolid = false, area = new Rect(0f, 0f, 0f, 0f), autoShoot = 0 },
                    new EllenObjective { label = "elevator", waypoint = 2, kind = 0, probe = new Vector2(5f, -40.7f), focus = new Vector2(7.57f, -35.7f), wantSolid = false, area = new Rect(0f, 0f, 0f, 0f), autoShoot = 0 },
                }
            },
            new EllenStage
            {
                label = "Zone2c", behaviorName = "EllenZone2c", requiredItem = "Key3",
                obsVersion = 2, jumpBranch = 3, attackBranch = 0,
                goal = new Vector2(12.6f, -7.1f), goalRadius = 1, goalHalfHeight = 2,
                killY = -12, stallSteps = 750, enemies = false, exitsScene = false, isFinal = true,
                enemyGateWaypoint = -1, enemyGateArea = new Rect(0f, 0f, 0f, 0f), platformObsArea = new Rect(0f, 0f, 0f, 0f),
                waypoints = new Vector2[] {  },
                waypointSizes = new Vector2[] {  },
                objectives = new EllenObjective[]
                {
                }
            },
        };
    }
}
#endif
