using UnityEngine;
using UnityEditor;
using System.IO;

public class PrefabIconMaker : EditorWindow
{
    [MenuItem("Assets/Create 2D Icon From Prefab", false, 20)]
    private static void CreateIcon()
    {
        GameObject selected = Selection.activeGameObject;
        if (selected == null)
        {
            Debug.LogWarning("Please select a 3D Prefab in the Project window first.");
            return;
        }

        // Generate asset preview texture
        Texture2D preview = AssetPreview.GetAssetPreview(selected);
        if (preview == null)
        {
            Debug.LogWarning("Preview is still loading or unavailable. Select the object, wait a second, and try again.");
            return;
        }

        byte[] bytes = preview.EncodeToPNG();
        string dirPath = Application.dataPath + "/interaction/";
        if (!Directory.Exists(dirPath)) Directory.CreateDirectory(dirPath);

        string filePath = dirPath + selected.name + "_Icon.png";
        File.WriteAllBytes(filePath, bytes);
        AssetDatabase.Refresh();

        // Convert the imported PNG to a 2D Sprite
        string relativePath = "Assets/interaction/" + selected.name + "_Icon.png";
        TextureImporter importer = AssetImporter.GetAtPath(relativePath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.SaveAndReimport();
        }

        Debug.Log("Created sprite icon at: " + relativePath);
    }
}