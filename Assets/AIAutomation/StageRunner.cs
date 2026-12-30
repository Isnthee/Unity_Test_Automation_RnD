#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gamekit2D
{
    // Test setup is deliberately separate from policy execution and functional assertions.
    public static class StageRunner
    {
        [Serializable]
        sealed class StartPoint
        {
            public string stage, scene, fromStage;
            public float x, scanFromY, floorY, tolerance;
        }

        [Serializable] sealed class Catalog { public StartPoint[] starts; }
        static bool prepared;

        public static IEnumerator Prepare(string stage)
        {
            if (EllenRun.Active) throw new InvalidOperationException("SETUP previous session still active");
            prepared = false;
            string path = Path.Combine(Application.dataPath, "..", "Config", "EllenQA", "StageStarts.json");
            var config = JsonUtility.FromJson<Catalog>(File.ReadAllText(path));
            var point = config.starts.SingleOrDefault(s => s.stage == stage);
            int index = Array.FindIndex(EllenStage.Route, s => s.label == stage);
            if (point == null || index < 0 || point.tolerance <= 0f || !stage.StartsWith(point.scene, StringComparison.Ordinal))
                throw new InvalidOperationException("SETUP missing or invalid start point " + stage);

            int first = string.IsNullOrEmpty(point.fromStage) ? index : Array.FindIndex(EllenStage.Route, s => s.label == point.fromStage);
            if (stage == "Zone4c" && EllenRun.LaunchArguments.Contains("-ellenFromZone4b"))
            {
                point = config.starts.Single(s => s.stage == "Zone4b");
                first = Array.FindIndex(EllenStage.Route, s => s.label == point.stage);
            }
            if (first < 0 || first > index || !EllenStage.Route[first].label.StartsWith(point.scene, StringComparison.Ordinal))
                throw new InvalidOperationException("SETUP invalid approach " + point.fromStage);
            EllenRun.Open(first, true, through: index);
            yield return SceneManager.LoadSceneAsync($"Assets/2DGamekit/Scenes/{point.scene}.unity", LoadSceneMode.Single);
            var player = EllenRun.StagePlayer;
            if (!EllenRun.Active || !player || player.gameObject.scene.name != point.scene)
                throw new InvalidOperationException("SETUP scene load " + EllenRun.Result);

            var controller = player.GetComponent<CharacterController2D>();
            var body = player.GetComponent<Rigidbody2D>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!PlayerInput.Instance || !PlayerInput.Instance.HaveControl)
            {
                if (!EllenRun.Active || clock.Elapsed.TotalSeconds > 10)
                    throw new InvalidOperationException("SETUP control timeout " + EllenRun.Result);
                yield return null;
            }

            // Only move the character once, before attaching any agent. A MovePosition
            // over the full level would be truncated by the 2D physics velocity limit.
            var hits = Physics2D.RaycastAll(new Vector2(point.x, point.scanFromY), Vector2.down,
                                             30f, controller.groundedLayerMask);
            var floor = hits.FirstOrDefault(h => !h.collider.isTrigger && h.normal.y > 0.8f
                && !h.collider.GetComponentInParent<MovingPlatform>()
                && Mathf.Abs(h.point.y - point.floorY) <= point.tolerance);
            if (!floor.collider)
                throw new InvalidOperationException($"SETUP no safe floor at x={point.x} hits=" +
                    string.Join(",", hits.Select(h => $"{h.collider.name}@{h.point.y}")));
            body.position = floor.point + Vector2.up * 0.02f;
            Debug.Log($"ELLEN_QA PREPARE stage={stage} index={index} from={EllenStage.Route[first].label} scene={point.scene} floor={floor.point} object={floor.collider.name} waypoint=0");
            int stable = 0;
            clock.Restart();
            while (stable < 3)
            {
                yield return new WaitForFixedUpdate();
                if (!EllenRun.Active || clock.Elapsed.TotalSeconds > 10)
                    throw new InvalidOperationException($"SETUP could not settle on ground at {body.position} {EllenRun.Result}");
                stable = controller.IsGrounded && PlayerInput.Instance.HaveControl ? stable + 1 : 0;
            }
            if (Mathf.Abs(body.position.x - point.x) > 0.25f || Mathf.Abs(body.position.y - point.floorY) > point.tolerance
                || player.damageable.CurrentHealth < 1 || EllenRun.Actions != 0)
                throw new InvalidOperationException("SETUP unsafe start " + body.position);
            prepared = true;
            Debug.Log($"ELLEN_QA READY stage={stage} pos={body.position} hp={player.damageable.CurrentHealth} grounded={controller.IsGrounded} actions={EllenRun.Actions}");
        }

        public static void StartPolicy()
        {
            if (!prepared || !EllenRun.SingleStage || !EllenRun.Active)
                throw new InvalidOperationException("SETUP stage must be prepared first");
            prepared = false;
            EllenRun.StartPolicy(EllenRun.StagePlayer);
        }
    }
}
#endif
