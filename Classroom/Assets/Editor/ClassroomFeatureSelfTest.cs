using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ClassroomVR.EditorTools
{
    public static class ClassroomFeatureSelfTest
    {
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(ClassroomDemoBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            var boards = UnityEngine.Object.FindObjectsOfType<BlackboardDrawing>(true);
            if (boards.Length != 2)
                throw new Exception($"Expected 2 blackboards, found {boards.Length}");

            var dispenser = UnityEngine.Object.FindObjectOfType<ChalkDispenser>(true);
            if (dispenser == null)
                throw new Exception("ChalkDispenser missing");

            dispenser.DebugInitialize();
            if (dispenser.DebugSlotCount != 4)
                throw new Exception($"Expected 4 chalk slots, found {dispenser.DebugSlotCount}");

            var initialChalks = dispenser.DebugActiveChalkCount;
            if (initialChalks < 4)
                throw new Exception($"Expected at least 4 chalks, found {initialChalks}");

            InitializeBoard(boards[0]);
            InitializeBoard(boards[1]);
            if (BlackboardDrawing.Boards.Count != 2)
                throw new Exception($"Board registry count is {BlackboardDrawing.Boards.Count}, expected 2");

            foreach (var board in boards)
            {
                var surface = board.transform;
                var start = surface.TransformPoint(new Vector3(-0.4f, 0f, 0.015f));
                var end = surface.TransformPoint(new Vector3(0.4f, 0.1f, 0.015f));
                if (!board.BeginStroke(start, Color.white))
                    throw new Exception($"BeginStroke failed on {board.name}");
                for (int i = 1; i <= 8; i++)
                    board.ContinueStroke(Vector3.Lerp(start, end, i / 8f));
                if (board.StrokeCount == 0)
                    throw new Exception($"No stroke recorded on {board.name}");
            }

            BlackboardDrawing.ClearAll();
            foreach (var board in boards)
            {
                if (board.StrokeCount != 0)
                    throw new Exception($"ClearAll failed on {board.name}");
            }

            var renderers = UnityEngine.Object.FindObjectsOfType<Renderer>(true).Length;
            var colliders = UnityEngine.Object.FindObjectsOfType<Collider>(true).Length;
            var rigidbodies = UnityEngine.Object.FindObjectsOfType<Rigidbody>(true).Length;

            dispenser.DebugRespawn(0);
            if (dispenser.DebugActiveChalkCount <= initialChalks)
                throw new Exception("Chalk dispenser did not spawn a replacement");

            Debug.Log($"SELFTEST_OK boards={boards.Length} slots={dispenser.DebugSlotCount} " +
                      $"initialChalks={initialChalks} afterRespawn={dispenser.DebugActiveChalkCount} " +
                      $"renderers={renderers} colliders={colliders} rigidbodies={rigidbodies} scene={scene.name}");
        }

        static void InitializeBoard(BlackboardDrawing board)
        {
            var onEnable = typeof(BlackboardDrawing).GetMethod("OnEnable",
                BindingFlags.Instance | BindingFlags.NonPublic);
            onEnable?.Invoke(board, null);

            var strokesField = typeof(BlackboardDrawing).GetField("m_Strokes",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (strokesField != null && strokesField.GetValue(board) == null)
            {
                var awake = typeof(BlackboardDrawing).GetMethod("Awake",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                awake?.Invoke(board, null);
            }
        }
    }
}
