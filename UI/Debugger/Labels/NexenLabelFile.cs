using Nexen.Config;
using Nexen.Debugger.Labels;
using Nexen.Interop;
using Nexen.Utilities;
using Nexen.Windows;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nexen.Debugger.Labels
{
	public class NexenLabelFile
	{
		public static void Import(string path, bool showResult, Action resetLabels)
		{
			List<CodeLabel> labels = new List<CodeLabel>(1000);

			int errorCount = 0;
			List<CodeLabel> parsed;
			bool isNative = Path.GetExtension(path).Equals("." + FileDialogHelper.NexenLabelExt, StringComparison.OrdinalIgnoreCase);
			if(isNative) {
				parsed = NexenLabelFormat.Read(path);
			} else {
				parsed = new List<CodeLabel>();
				foreach(string row in File.ReadAllLines(path, Encoding.UTF8)) {
					CodeLabel? label = CodeLabel.FromString(row);
					if(label == null) {
						errorCount++;
					} else {
						parsed.Add(label);
					}
				}
			}

			foreach(CodeLabel label in parsed) {
				if(ConfigManager.Config.Debug.Integration.IsMemoryTypeImportEnabled(label.MemoryType) &&
					(label.Label.Length > 0 || ConfigManager.Config.Debug.Integration.ImportComments)) {
					int memorySize = isNative ? DebugApi.GetMemorySize(label.MemoryType) : 0;
					if(memorySize > 0 && (ulong)label.Address + label.Length > (uint)memorySize) {
						throw new InvalidDataException($"Label '{label.Label}' exceeds the available {label.MemoryType} memory range.");
					}
					labels.Add(label);
				}
			}
			resetLabels();
			LabelManager.SetLabels(labels);

			if(showResult) {
				NexenMsgBox.Show(null, errorCount == 0 ? "ImportLabels" : "ImportLabelsWithErrors", MessageBoxButtons.OK, MessageBoxIcon.Question, labels.Count.ToString(), errorCount.ToString());
			}
		}

		public static void Export(string path)
		{
			NexenLabelFormat.Write(path, LabelManager.GetAllLabels(), EmuApi.GetRomInfo());
		}
	}
}
