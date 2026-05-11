Phase 1: Bootstrapping & Stitching
  - Add WinForms module detection in WpfProcess
  - Implement WPF/WinForms tree traversal stitching (ElementHost/WindowsFormsHost)
  - Output unified hybrid JSON tree to client

Phase 2: Property Mapping & Element API
  - Create WinFormsControlTreeItem representing WinForms nodes
  - Map basic properties (Text, Name, Enabled, Visible, Bounds) to the Unified API

Phase 3: Interaction implementation
  - Implement Click, Focus, and TypeText commands for WinForms targets
  - Implement WinForms DrawToBitmap screenshot capturing

Phase 4: Optimization & Testing
  - Test hybrid application scenarios (e.g. WPF app hosting legacy WinForms user controls)
  - Ensure zero memory leaks on WinForms control destruction