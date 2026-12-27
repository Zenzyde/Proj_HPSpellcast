using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

public partial class ImageUploadManager : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void OpenImagePicker();

    [DllImport("__Internal")]
    private static extern void FreeImageBuffer(int pointer);
#endif

	[Serializable]
	private class ImagePayload
	{
		public string name;
		public int pointer;
		public int length;
	}

	public void UploadImages()
	{
#if UNITY_WEBGL && !UNITY_EDITOR
    	OpenImagePicker();
#else
		Debug.Log("Image uploading is only available in WebGL.");
#endif
	}

	public void OnUploadComplete()
	{
		Debug.Log("Image upload completed.");
	}

	public void OnImageError(string message)
	{
		Debug.LogError($"Image upload error: {message}");
	}

	public void OnImageBytes(string json)
	{
		ImagePayload payload = JsonUtility.FromJson<ImagePayload>(json);

#if UNITY_WEBGL && !UNITY_EDITOR
        try
        {
            if (payload.length <= 0 || payload.length > 10 * 1024 * 1024)
                return;

            byte[] imageBytes = new byte[payload.length];

            Marshal.Copy(
                new IntPtr(payload.pointer),
                imageBytes,
                0,
                payload.length
            );

            ProcessImage(payload.name, imageBytes);
        }
        finally
        {
            FreeImageBuffer(payload.pointer);
        }
#endif
	}

	private void ProcessImage(string filename, byte[] imageBytes)
	{
		// Validate that the uploaded image can be decoded.
		Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);

		try
		{
			if (!texture.LoadImage(imageBytes))
			{
				Debug.LogError($"Could not decode {filename}");
				return;
			}

			Debug.Log(
				$"Processing {filename}: {texture.width}x{texture.height}"
			);

			WandController wand = FindAnyObjectByType<WandController>();

			if (wand != null)
			{
				wand.AddSpellPattern(imageBytes, filename);
			}
			else
			{
				Debug.LogError("Could not find WandController.");
			}
		}
		finally
		{
			Destroy(texture);
		}
	}
}