"""Health check route."""
from flask import Blueprint, jsonify
from app.database import db

health_bp = Blueprint('health', __name__)


@health_bp.route('', methods=['GET'])
@health_bp.route('/', methods=['GET'])
def health_check():
    """Basic health check - verifies API and database are up."""
    try:
        db.session.execute(db.text('SELECT 1'))
        db_status = 'ok'
    except Exception as e:
        db_status = f'error: {str(e)}'
    
    return jsonify({
        'status': 'ok' if db_status == 'ok' else 'degraded',
        'api': 'ok',
        'database': db_status,
        'version': '1.0.0'
    }), 200 if db_status == 'ok' else 503
