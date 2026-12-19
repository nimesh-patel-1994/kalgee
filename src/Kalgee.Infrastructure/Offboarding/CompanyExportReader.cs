using System.Data;

using Kalgee.Application.Platform.Offboarding;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using Npgsql;

namespace Kalgee.Infrastructure.Offboarding;

/// <summary>The allow-list of the export and its reader. Every query names the one company.</summary>
public sealed class CompanyExportReader : ICompanyExportReader
{
    /// <summary>
    /// Table, the column that names the company, and the exported columns. A new tenant table, or column, is added here or to the
    /// list of what is left out, which the integration tests check.
    /// </summary>
    public static IReadOnlyList<(string Table, string Key, string Columns)> Tables { get; } =
    [
        ("companies", "id", "id,name,gstin,pan,state_code,address_line1,address_line2,city,pincode,contact_email,contact_phone,currency,timezone,fy_start_month,status,logo_file_id,created_at,updated_at,deleted_at"),
        ("users", "company_id", "id,company_id,role_kind,full_name,email,mobile,status,admin_role_id,photo_file_id,last_login_at,password_changed_at,created_at,updated_at"),
        ("user_sessions", "company_id", "id,company_id,user_id,device_name,platform,app_version,user_agent,ip_address,last_activity_at,revoked_at,revoke_reason,created_at"),
        ("roles", "company_id", "id,company_id,name,description,created_at,updated_at"),
        ("role_permissions", "company_id", "company_id,role_id,module_code,action,created_at"),
        ("user_roles", "company_id", "company_id,user_id,role_id,created_at"),
        ("company_status_history", "company_id", "id,company_id,from_status,to_status,source,reason,changed_by,changed_at"),
        ("audit_log", "company_id", "id,company_id,occurred_at,actor_user_id,actor_role_kind,via_impersonation,entity_type,entity_id,action,changes,ip,trace_id"),
        ("files", "company_id", "id,company_id,purpose,content_type,size_bytes,original_name,created_at,created_by"),
        ("idempotency_keys", "company_id", "id,company_id,user_id,method,route,status,response_status,resource_id,created_at,expires_at"),
        ("subscriptions", "company_id", "id,company_id,plan_id,cycle,status,start_date,end_date,paused_on,cancel_at_end,price,grace_days,max_staff,max_products,max_orders_per_month,api_requests_per_minute,ecommerce,modules,created_at,updated_at"),
        ("subscription_events", "company_id", "id,company_id,subscription_id,action,from_status,to_status,details,reason,actor_user_id,occurred_at"),
        ("subscription_invoices", "company_id", "id,company_id,subscription_id,number,financial_year,issue_date,period_start,period_end,supplier,recipient,place_of_supply,sac,tax_rate,taxable_value,cgst,sgst,igst,total,status,paid_at,created_at"),
        ("subscription_payments", "company_id", "id,company_id,invoice_id,method,manual_method,status,amount,reference,razorpay_order_id,razorpay_payment_id,paid_at,created_at"),
        ("usage_counters", "company_id", "id,company_id,metric,period,value,updated_at"),
        ("notifications", "company_id", "id,company_id,user_id,type,title,body,link,read_at,created_at"),
        ("notification_preferences", "company_id", "id,company_id,user_id,type,email_enabled,updated_at"),
        // The bank account number and the company's keys are secrets and are never exported.
        ("company_settings", "company_id", "id,company_id,fssai_licence_number,bank_name,bank_branch,bank_ifsc,bank_account_holder,invoice_template,invoice_prefix,expiry_alert_days,approval_value,po_approval_value,idle_timeout_minutes,rmc_price_basis,invoice_terms,upi_id,print_bank_on_invoice,created_at,updated_at"),
        ("master_configuration", "company_id", "id,company_id,feature_code,enabled,settings,created_at,updated_at"),
        ("units", "company_id", "id,company_id,code,name,decimals,created_at,updated_at"),
        ("unit_conversions", "company_id", "id,company_id,from_unit_id,to_unit_id,factor,created_at,updated_at"),
        ("categories", "company_id", "id,company_id,name,parent_id,global_parent_id,profile_code,created_at,updated_at"),
        ("brands", "company_id", "id,company_id,name,created_at,updated_at"),
        ("products", "company_id", "id,company_id,name,sku,barcode,category_id,global_category_id,brand_id,unit_id,description,visible_on_website,active,cost_price,mrp,selling_price,wholesale_price,hsn_code,tax_type,tax_on_default,cgst_rate,sgst_rate,igst_rate,created_at,updated_at"),
        ("product_images", "company_id", "id,company_id,product_id,file_id,sort_order,created_at"),
        ("product_compliance", "company_id", "product_id,company_id,profile_code,values,created_at,updated_at"),
        ("stock_items", "company_id", "id,company_id,item_type,ref_id,unit_id,holding_kind,on_hand_qty,min_stock_qty,reorder_qty,created_at,updated_at"),
        ("inventory_lots", "company_id", "id,company_id,stock_item_id,lot_number,supplier_id,qty_received,qty_on_hand,unit_cost,expiry_date,received_at,status,source_type,source_id,created_at,updated_at"),
        ("stock_batches", "company_id", "id,company_id,stock_item_id,batch_number,manufactured_on,expiry_date,qty_on_hand,unit_cost,selling_price,mrp,received_at,status,source_type,source_id,created_at,updated_at"),
        ("stock_movements", "company_id", "id,company_id,stock_item_id,inventory_lot_id,stock_batch_id,movement_source,qty_delta,unit_cost,balance_after,reason,source_type,source_id,occurred_at,device_created_at,created_by"),
        ("stock_adjustments", "company_id", "id,company_id,kind,stock_item_id,direction,quantity,unit_cost,value,reason,wastage_reason,holding_id,pinned_holding_id,new_holding,status,approval_request_id,failure_reason,decided_at,created_at,created_by,updated_at"),
        ("raw_materials", "company_id", "id,company_id,code,name,unit_id,category_id,default_supplier_id,standard_price,active,created_at,updated_at"),
        ("packing_items", "company_id", "id,company_id,name,kind,unit_id,price,active,created_at,updated_at"),
        ("labels", "company_id", "id,company_id,name,product_id,size,language,unit_id,price,design_file_id,active,created_at,updated_at"),
        ("price_history", "company_id", "id,company_id,stock_item_id,inventory_lot_id,source,unit_price,quantity,supplier_id,effective_at,created_at,created_by"),
        ("alerts", "company_id", "id,company_id,kind,stock_item_id,holding_id,threshold_days,on_hand_at_raise,expiry_date,raised_at,acknowledged_at,acknowledged_by,resolved_at"),
        ("purchase_orders", "company_id", "id,company_id,number,supplier_id,order_date,expected_date,status,approval,approval_request_id,rejection_note,source_alert_id,notes,subtotal,tax_total,grand_total,created_at,created_by,updated_at"),
        ("purchase_order_lines", "company_id", "id,company_id,purchase_order_id,line_no,stock_item_id,quantity,rate,igst_rate,cgst_rate,sgst_rate,taxable,tax_amount,received_qty,billed_qty"),
        ("goods_receipts", "company_id", "id,company_id,number,purchase_order_id,supplier_id,received_on,challan_number,notes,created_at,created_by,updated_at"),
        ("goods_receipt_lines", "company_id", "id,company_id,goods_receipt_id,purchase_order_line_id,stock_item_id,quantity,unit_cost,inventory_lot_id,stock_batch_id,billed_qty"),
        ("goods_receipt_photos", "company_id", "company_id,goods_receipt_id,file_id,sort_order,created_at"),
        ("purchase_bills", "company_id", "id,company_id,number,supplier_id,supplier_bill_number,bill_date,due_date,goods_receipt_id,supplier_gstin,supplier_state_code,supply_type,freight,freight_igst_rate,freight_cgst_amount,freight_sgst_amount,freight_igst_amount,other_charges,other_charges_igst_rate,other_charges_cgst_amount,other_charges_sgst_amount,other_charges_igst_amount,round_off,subtotal,cgst_total,sgst_total,igst_total,grand_total,attachment_file_id,created_at,created_by,updated_at"),
        ("purchase_bill_lines", "company_id", "id,company_id,purchase_bill_id,line_no,stock_item_id,hsn_code,goods_receipt_line_id,inventory_lot_id,stock_batch_id,quantity,rate,discount,net_rate,taxable,igst_rate,cgst_rate,sgst_rate,cgst_amount,sgst_amount,igst_amount,returned_qty"),
        ("debit_notes", "company_id", "id,company_id,number,purchase_bill_id,supplier_id,note_date,reason,taxable_total,cgst_total,sgst_total,igst_total,grand_total,created_at,created_by,updated_at"),
        ("debit_note_lines", "company_id", "id,company_id,debit_note_id,purchase_bill_line_id,quantity,net_rate,taxable,cgst_amount,sgst_amount,igst_amount"),
        ("supplier_payments", "company_id", "id,company_id,number,supplier_id,paid_on,amount,mode,reference,note,allocated_amount,created_at,created_by,updated_at"),
        ("payment_allocations", "company_id", "id,company_id,supplier_payment_id,purchase_bill_id,amount,allocated_at"),
        ("customers", "company_id", "id,company_id,name,mobile,email,gstin,state_code,billing_line1,billing_line2,billing_city,billing_pincode,shipping_line1,shipping_line2,shipping_city,shipping_pincode,shipping_state_code,customer_type,payment_terms_days,active,created_at,updated_at"),
        ("sales_invoices", "company_id", "id,company_id,number,invoice_date,bill_type,invoice_type,status,customer_id,buyer_name,buyer_mobile,buyer_email,buyer_gstin,buyer_address,buyer_state_code,ship_to_address,ship_to_state_code,seller_gstin,seller_state_code,place_of_supply_state_code,supply_type,prices_include_tax,taxable_total,cgst_total,sgst_total,igst_total,charges_total,round_off,grand_total,due_date,notes,transporter_name,transporter_id,vehicle_number,eway_bill_number,irn,ack_number,ack_date,signed_qr,delivery_challan_id,source,client_id,provisional_number,device_created_at,cancelled_at,cancelled_by,cancel_reason,created_at,created_by,updated_at"),
        ("sales_invoice_lines", "company_id", "id,company_id,sales_invoice_id,line_no,request_line_index,product_id,stock_item_id,stock_batch_id,batch_number,expiry_date,mrp,item_name,hsn_code,unit_code,quantity,rate,discount,tax_type,taxable,igst_rate,cgst_rate,sgst_rate,cgst_amount,sgst_amount,igst_amount,line_total,returned_qty,delivery_challan_line_id"),
        ("sales_invoice_charges", "company_id", "id,company_id,sales_invoice_id,line_no,label,amount,igst_rate,cgst_rate,sgst_rate,cgst_amount,sgst_amount,igst_amount"),
        ("credit_notes", "company_id", "id,company_id,number,sales_invoice_id,customer_id,note_date,reason,invoice_type,supply_type,place_of_supply_state_code,taxable_total,cgst_total,sgst_total,igst_total,round_off,grand_total,created_at,created_by,updated_at"),
        ("credit_note_lines", "company_id", "id,company_id,credit_note_id,sales_invoice_line_id,quantity,restocked,taxable,cgst_amount,sgst_amount,igst_amount"),
        ("delivery_challans", "company_id", "id,company_id,number,challan_date,purpose,customer_id,consignee_name,consignee_address,status,value_total,notes,created_at,created_by,updated_at"),
        ("delivery_challan_lines", "company_id", "id,company_id,delivery_challan_id,line_no,product_id,stock_item_id,stock_batch_id,batch_number,expiry_date,quantity,rate,invoiced_qty,returned_qty"),
        ("customer_receipts", "company_id", "id,company_id,number,customer_id,sales_invoice_id,received_on,amount,mode,reference,note,allocated_amount,created_at,created_by,updated_at"),
        ("receipt_allocations", "company_id", "id,company_id,customer_receipt_id,sales_invoice_id,amount,allocated_at"),
        ("approval_requests", "company_id", "id,company_id,request_type,entity_id,amount,requested_by,requested_at,status,decided_by,decided_at,via_impersonation,note,created_at,updated_at"),
        ("suppliers", "company_id", "id,company_id,name,contact_person,phone,email,address_line1,address_line2,city,pincode,state_code,gstin,payment_terms_days,active,created_at,updated_at"),
        ("company_tax_defaults", "company_id", "id,company_id,tax_system_id,cgst_rate,sgst_rate,igst_rate,prices_include_tax,created_at,updated_at"),
        // The hash of the uploaded file is not data of the company.
        ("import_jobs", "company_id", "id,company_id,entity,format,file_name,status,total_rows,valid_rows,invalid_rows,imported_rows,created_count,updated_count,unchanged_count,duplicate_of_job_id,error_code,confirmed_by,confirmed_at,confirmed_via_impersonation,completed_at,created_at,created_by,updated_at"),
        ("import_rows", "company_id", "id,company_id,import_job_id,row_number,status,action,natural_key,values,errors,target_id"),
        ("tax_rate_changes", "company_id", "id,company_id,scope,product_id,source,old_cgst,old_sgst,old_igst,new_cgst,new_sgst,new_igst,products_affected,changed_by,via_impersonation,changed_at"),
    ];

    private readonly AppDbContext _db;

    public CompanyExportReader(AppDbContext db)
    {
        _db = db;
    }

    public async Task<CompanyExportData> ReadAsync(Guid companyId, CancellationToken cancellationToken)
    {
        // One snapshot for all tables.
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var connection = (NpgsqlConnection)_db.Database.GetDbConnection();
        var npgsql = (NpgsqlTransaction)transaction.GetDbTransaction();

        var tables = new List<ExportTable>();
        foreach (var (table, key, columns) in Tables)
        {
            var names = columns.Split(',');
            // The platform staff's address is not the company's data (SEC-BE-015).
            var select = string.Join(", ", names.Select(n => table == "audit_log" && n == "ip"
                ? "case when actor_role_kind = 'super_admin' then null else ip::text end"
                : $"\"{n}\"::text"));
            var rows = await QueryAsync($"select {select} from {table} where {key} = @company order by 1, 2", names.Length);
            tables.Add(new ExportTable(table, names, rows));
        }

        // The company's own files, and its logo, which is a platform file.
        var files = await QueryAsync(
            """
            select id::text, content_type, storage_key from files
            where company_id = @company or id = (select logo_file_id from companies where id = @company)
            """,
            3);
        await transaction.CommitAsync(cancellationToken);
        return new CompanyExportData(tables, [.. files.Select(f => new ExportFile(Guid.Parse(f[0]!), f[1]!, f[2]!))]);

        async Task<List<IReadOnlyList<string?>>> QueryAsync(string sql, int width)
        {
            // The table and column names are the constants above; the company id is a parameter.
#pragma warning disable CA2100
            await using var command = new NpgsqlCommand(sql, connection, npgsql);
#pragma warning restore CA2100
            command.Parameters.AddWithValue("company", companyId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var rows = new List<IReadOnlyList<string?>>();
            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new string?[width];
                for (var i = 0; i < width; i++)
                {
                    row[i] = await reader.IsDBNullAsync(i, cancellationToken) ? null : reader.GetString(i);
                }

                rows.Add(row);
            }

            return rows;
        }
    }
}
