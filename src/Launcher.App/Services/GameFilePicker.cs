using System.Windows;
using Launcher.Core.Services;
using Microsoft.Win32;

namespace Launcher.App.Services;

public sealed class GameFilePicker
{
    public SelectedGameFile? Pick(Window owner)
    {
        var picker = new OpenFileDialog
        {
            Title = "Choose a game file",
            Filter = "Game files (*.exe;*.lnk;*.bat)|*.exe;*.lnk;*.bat",
            CheckFileExists = true,
            DereferenceLinks = false
        };

        return picker.ShowDialog(owner) == true ? WindowsGameFile.Resolve(picker.FileName) : null;
    }
}
