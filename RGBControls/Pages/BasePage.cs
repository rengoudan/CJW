using JwData;
using System.ComponentModel;

namespace RGBJWMain.Pages
{
    using RGBControls.Classes;
    public partial class BasePage : AppPage
    {
        public JwDataContext? dbContext;
        public BasePage()
        {
            InitializeComponent();
        }

        public virtual void InitData()
        {
            //dbContext = ContextFactory.GetContext();
            //BindingList = dbContext.Set<TModel>().Local.ToBindingList();
        }

        public bool HasSelectedRow;

        public DataGridViewRow? SelectedRow;

        public bool IsClose = false;

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            IsClose = true;
            //ContextFactory.DisposeContext();
            //this.dbContext?.Dispose();
            //this.dbContext = null;
        }

    }
}
