using System.Collections.Generic;
using System.ComponentModel;
using UnityEditor;
using UnityEngine;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Samples
{
    /// <summary>
    /// Sample of a custom tool written as one static method: its parameters are the options, and what it returns is
    /// the result.
    /// </summary>
    public static class PlaceCubesCommand
    {
        [UnityCliLoopTool, Description("Place cubes in a row in the open scene.")]
        public static List<string> PlaceCubes(
            [Description("Name of the cubes, followed by their number")] string name,
            [Description("How many cubes")] int count = 3,
            [Description("Distance from one cube to the next")] float spacing = 1.5f)
        {
            List<string> names = new();
            for (int i = 0; i < count; i++)
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = $"{name} {i + 1}";
                cube.transform.position = new Vector3(i * spacing, 0f, 0f);
                Undo.RegisterCreatedObjectUndo(cube, "Place Cubes");
                names.Add(cube.name);
            }

            return names;
        }
    }
}
